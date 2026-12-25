package hcl.replay;

import com.mojang.brigadier.builder.LiteralArgumentBuilder;
import com.mojang.brigadier.exceptions.CommandSyntaxException;
import java.io.IOException;
import java.lang.reflect.Method;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Optional;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.ConcurrentHashMap;
import net.minecraft.ChatFormatting;
import net.minecraft.commands.CommandSourceStack;
import net.minecraft.commands.Commands;
import net.minecraft.commands.arguments.IntegerArgument;
import net.minecraft.core.Holder;
import net.minecraft.core.registries.Registries;
import net.minecraft.network.chat.ClickEvent;
import net.minecraft.network.chat.Component;
import net.minecraft.network.chat.HoverEvent;
import net.minecraft.network.chat.MutableComponent;
import net.minecraft.network.protocol.Packet;
import net.minecraft.network.protocol.game.*;
import net.minecraft.resources.Identifier;
import net.minecraft.resources.ResourceKey;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.effect.MobEffectInstance;
import net.minecraft.world.effect.MobEffects;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.PositionMoveRotation;
import net.minecraft.world.entity.monster.Monster;
import net.minecraft.world.level.GameType;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.dimension.DimensionType;
import net.minecraft.world.phys.Vec3;

/**
 * «/muertes»: volver a ver las muertes guardadas en mitad de la partida.
 * Solo cambia la pantalla de quien la ve, que cree estar en otra dimensión. En el servidor su personaje no se mueve ni
 * cambia de modo, así que si algo se corta a medias no hay nada que arreglar; mientras tanto nada puede hacerle daño.
 */
public final class Theater {
    private static final ResourceKey<Level> STAGE = ResourceKey.create(Registries.DIMENSION, Identifier.fromNamespaceAndPath("hcl", "repeticion"));
    private static final int SETTLE = 40, PAGE = 8, CALM = 200, GRACE = 60;

    private static final Map<UUID, Theater> watching = new ConcurrentHashMap<>();
    private static final Map<UUID, Integer> hurt = new HashMap<>(), grace = new HashMap<>();
    private static final Set<UUID> loading = ConcurrentHashMap.newKeySet();
    /** Si una versión nueva de Minecraft deja sin efecto los filtros, no se ofrece: el jugador se movería a ciegas. */
    private static volatile boolean filtersOut, filtersIn;
    private static volatile boolean ours;

    private final ServerPlayer player;
    private final Archive.Clip clip;
    private int pass = 0, frame = -SETTLE, ticks = 0;
    private volatile boolean leave;

    private Theater(ServerPlayer player, Archive.Clip clip) { this.player = player; this.clip = clip; }

    // ---------- lo que llaman los mixins ----------

    private static final Set<Class<?>> PASS_OUT = Set.of(
        ClientboundSystemChatPacket.class, ClientboundPlayerChatPacket.class, ClientboundDisguisedChatPacket.class, ClientboundDeleteChatPacket.class,
        ClientboundPlayerInfoUpdatePacket.class, ClientboundPlayerInfoRemovePacket.class, ClientboundTabListPacket.class, ClientboundServerDataPacket.class,
        ClientboundSetObjectivePacket.class, ClientboundSetDisplayObjectivePacket.class, ClientboundSetScorePacket.class, ClientboundResetScorePacket.class, ClientboundSetPlayerTeamPacket.class,
        ClientboundBossEventPacket.class, ClientboundSetTitleTextPacket.class, ClientboundSetSubtitleTextPacket.class, ClientboundSetTitlesAnimationPacket.class, ClientboundClearTitlesPacket.class,
        ClientboundCommandsPacket.class, ClientboundCommandSuggestionsPacket.class, ClientboundCustomChatCompletionsPacket.class,
        ClientboundUpdateAdvancementsPacket.class, ClientboundSelectAdvancementsTabPacket.class, ClientboundUpdateRecipesPacket.class,
        ClientboundRecipeBookAddPacket.class, ClientboundRecipeBookRemovePacket.class, ClientboundRecipeBookSettingsPacket.class,
        ClientboundAwardStatsPacket.class, ClientboundChangeDifficultyPacket.class, ClientboundCooldownPacket.class, ClientboundMapItemDataPacket.class,
        ClientboundChunkBatchStartPacket.class, ClientboundChunkBatchFinishedPacket.class, ClientboundSetChunkCacheRadiusPacket.class, ClientboundSetSimulationDistancePacket.class,
        ClientboundStartConfigurationPacket.class);
    private static final Set<Class<?>> PASS_IN = Set.of(
        ServerboundChatPacket.class, ServerboundChatAckPacket.class, ServerboundChatCommandPacket.class, ServerboundChatCommandSignedPacket.class, ServerboundChatSessionUpdatePacket.class,
        ServerboundCommandSuggestionPacket.class, ServerboundChunkBatchReceivedPacket.class, ServerboundConfigurationAcknowledgedPacket.class, ServerboundClientTickEndPacket.class);

    private static boolean ofWorld(Packet<?> p) { return p.getClass().getName().startsWith("net.minecraft.network.protocol.game."); }

    /** ¿Hay que callarse este mensaje del mundo de verdad? */
    public static boolean dropOut(ServerPlayer to, Packet<?> p) {
        filtersOut = true;
        return !ours && !watching.isEmpty() && to != null && watching.containsKey(to.getUUID()) && ofWorld(p) && !PASS_OUT.contains(p.getClass());
    }

    /** ¿Hay que ignorar lo que hace el jugador? Agacharse sirve para salir. */
    public static boolean dropIn(ServerPlayer from, Packet<?> p) {
        filtersIn = true;
        Theater t = watching.isEmpty() || from == null ? null : watching.get(from.getUUID());
        if (t == null || !ofWorld(p) || PASS_IN.contains(p.getClass())) return false;
        if (p instanceof ServerboundPlayerInputPacket i && i.input().shift() && t.frame > 0) t.leave = true;
        return true;
    }

    public static boolean ours() { return ours; }

    /** Mientras se ve una repetición, y un momento después, el personaje no puede sufrir daño ni lo ataca nadie. */
    public static boolean safe(Entity e) { return e instanceof ServerPlayer p && (watching.containsKey(p.getUUID()) || grace.containsKey(p.getUUID())); }

    static boolean allowDamage(Entity e) {
        if (!(e instanceof ServerPlayer p)) return true;
        if (safe(p)) return false;
        hurt.put(p.getUUID(), p.level().getServer().getTickCount());
        return true;
    }

    // ---------- órdenes ----------

    static LiteralArgumentBuilder<CommandSourceStack> command() {
        return Commands.literal("muertes")
            .executes(c -> list(c.getSource().getPlayerOrException(), 1))
            .then(Commands.argument("pagina", IntegerArgument.integer(1)).executes(c -> list(c.getSource().getPlayerOrException(), IntegerArgument.getInteger(c, "pagina"))))
            .then(Commands.literal("ver").then(Commands.argument("numero", IntegerArgument.integer(1)).executes(c -> watch(c.getSource().getPlayerOrException(), IntegerArgument.getInteger(c, "numero")))))
            .then(Commands.literal("salir").executes(c -> leave(c.getSource())));
    }

    private static int leave(CommandSourceStack s) throws CommandSyntaxException {
        Theater t = watching.get(s.getPlayerOrException().getUUID());
        if (t != null) t.leave = true;
        return 1;
    }

    private static int list(ServerPlayer p, int page) {
        MinecraftServer server = p.level().getServer();
        Archive.disk().execute(() -> {
            List<Component> lines = new ArrayList<>();
            try {
                List<Integer> ids = Archive.ids();
                int pages = Math.max(1, (ids.size() + PAGE - 1) / PAGE), n = Math.min(page, pages);
                if (ids.isEmpty()) lines.add(Component.literal("Todavía no hay ninguna muerte grabada.").withStyle(ChatFormatting.GRAY));
                else lines.add(Component.literal("☠ Muertes grabadas (" + ids.size() + ")").withStyle(ChatFormatting.RED, ChatFormatting.BOLD));
                for (int i = ids.size() - 1 - (n - 1) * PAGE; i >= 0 && i >= ids.size() - n * PAGE; i--)
                    try { lines.add(line(Archive.info(ids.get(i)), server)); }
                    catch (IOException | RuntimeException e) { ReplayMod.LOG.warn("Repetición ilegible: {}", ids.get(i), e); }
                if (pages > 1) {
                    MutableComponent nav = Component.empty();
                    if (n > 1) nav.append(button("[« Más recientes]", "/muertes " + (n - 1), ChatFormatting.YELLOW)).append(" ");
                    if (n < pages) nav.append(button("[Más antiguas »]", "/muertes " + (n + 1), ChatFormatting.YELLOW));
                    lines.add(nav);
                }
            }
            catch (IOException e) { lines.add(Component.literal("No se han podido leer las repeticiones.").withStyle(ChatFormatting.RED)); }
            server.execute(() -> lines.forEach(p::sendSystemMessage));
        });
        return 1;
    }

    private static Component line(Archive.Info i, MinecraftServer server) {
        MutableComponent m = i.playable() ? button("[▶ Ver]", "/muertes ver " + i.id(), ChatFormatting.GREEN)
            : Component.literal("[" + i.version() + "]").withStyle(s -> s.withColor(ChatFormatting.DARK_GRAY).withHoverEvent(new HoverEvent.ShowText(Component.literal("Se grabó con otra versión de Minecraft y ya no se puede ver"))));
        return m.append(Component.literal(new SimpleDateFormat(" dd/MM HH:mm  ").format(new Date(i.when()))).withStyle(s -> s.withColor(ChatFormatting.GRAY).withClickEvent(null).withHoverEvent(null)))
            .append(Component.empty().withStyle(s -> s.withColor(ChatFormatting.WHITE)).append(i.text(server.registryAccess())));
    }

    private static MutableComponent button(String text, String command, ChatFormatting color) {
        return Component.literal(text).withStyle(s -> s.withColor(color).withClickEvent(new ClickEvent.RunCommand(command)).withHoverEvent(new HoverEvent.ShowText(Component.literal(command))));
    }

    /** Con el personaje quieto en el mundo, solo se puede en un sitio tranquilo: no sirve para escaparse de un apuro. */
    private static String refusal(ServerPlayer p) {
        if (!filtersIn || !filtersOut) return "Las repeticiones no funcionan con esta versión de Minecraft.";
        if (Player.active()) return "Ya se está viendo una repetición.";
        if (watching.containsKey(p.getUUID()) || loading.contains(p.getUUID())) return "Ya estás viendo una repetición.";
        if (p.getHealth() <= 0 || p.isRemoved()) return "Ahora no se puede.";
        if (p.isPassenger() || p.isSleeping() || !(p.onGround() || p.isInWater() || p.isSpectator() || p.isCreative())) return "Ponte de pie en el suelo para ver una repetición.";
        Integer last = hurt.get(p.getUUID());
        if (p.isOnFire() || last != null && p.level().getServer().getTickCount() - last < CALM) return "Acabas de recibir daño: espera unos segundos.";
        if (!p.isSpectator() && !p.isCreative() && !p.level().getEntitiesOfClass(Monster.class, p.getBoundingBox().inflate(8, 5, 8)).isEmpty()) return "No se puede: hay monstruos cerca.";
        return null;
    }

    private static int watch(ServerPlayer p, int id) {
        String no = refusal(p);
        if (no != null) { say(p, no); return 0; }
        MinecraftServer server = p.level().getServer();
        loading.add(p.getUUID());
        Archive.disk().execute(() -> {
            Archive.Clip c = null;
            try { c = Archive.load(id, server.registryAccess()); }
            catch (IOException | RuntimeException e) { ReplayMod.LOG.warn("No se puede ver la repetición {}: {}", id, e.toString()); }
            Archive.Clip clip = c;
            server.execute(() -> {
                loading.remove(p.getUUID());
                if (p.hasDisconnected()) return;
                String now = clip == null ? "Esa repetición no existe o no se puede ver."
                    : !clip.hasGround() ? "Esa muerte se grabó sin el terreno y no se puede ver." : refusal(p);
                if (now != null) say(p, now); else new Theater(p, clip).open();
            });
        });
        return 1;
    }

    private static void say(ServerPlayer p, String text) { p.sendSystemMessage(Component.literal(text).withStyle(ChatFormatting.RED)); }

    // ---------- función ----------

    private void send(Packet<?> p) {
        ours = true;
        try { player.connection.send(p); }
        finally { ours = false; }
    }

    private void open() {
        MinecraftServer server = player.level().getServer();
        Holder<DimensionType> type = server.registryAccess().lookupOrThrow(Registries.DIMENSION_TYPE)
            .getOrThrow(ResourceKey.create(Registries.DIMENSION_TYPE, Identifier.parse(clip.dimension())));
        player.closeContainer();
        player.stopUsingItem();
        watching.put(player.getUUID(), this);
        send(new ClientboundRespawnPacket(new CommonPlayerSpawnInfo(type, STAGE, GameType.SPECTATOR, Optional.empty(), clip.flat(), Optional.empty(), 0, clip.seaLevel()), ClientboundRespawnPacket.KEEP_ALL_DATA));
        clip.setup().forEach(this::send);
        send(new ClientboundPlayerPositionPacket(-1, new PositionMoveRotation(clip.pos().add(0, 3, 0), Vec3.ZERO, 0, 45), Set.of()));
        send(new ClientboundUpdateMobEffectPacket(player.getId(), new MobEffectInstance(MobEffects.NIGHT_VISION, -1, 0, false, false, false), false));
    }

    static void tick(MinecraftServer server) {
        grace.values().removeIf(t -> server.getTickCount() > t);
        for (Theater t : List.copyOf(watching.values()))
            try { t.tick(); }
            catch (RuntimeException e) { ReplayMod.LOG.error("La repetición ha fallado", e); t.close(); }
    }

    private void tick() {
        if (player.hasDisconnected() || player.isRemoved()) { watching.remove(player.getUUID(), this); return; }
        if (leave) { close(); return; }
        if (ticks++ % 20 == 0) send(new ClientboundSetActionBarTextPacket(Component.literal("▶ REPETICIÓN · Así murió " + clip.info().name()).withStyle(ChatFormatting.RED, ChatFormatting.BOLD)
            .append(Component.literal("  Agáchate para salir").withStyle(s -> s.withColor(ChatFormatting.GRAY).withBold(false)))));
        if (++frame <= 0) return;
        List<List<Packet<?>>> now = clip.passes().get(pass);
        if (frame <= now.size()) { now.get(frame - 1).forEach(this::send); return; }
        frame = -5;
        if (++pass >= clip.passes().size()) close();
    }

    private static final Method UNREMOVE;
    static {
        try { UNREMOVE = Entity.class.getDeclaredMethod("unsetRemoved"); UNREMOVE.setAccessible(true); }
        catch (NoSuchMethodException e) { throw new IllegalStateException(e); }
    }

    private void close() {
        try { restore(); }
        catch (ReflectiveOperationException | RuntimeException e) {
            // Que vuelva a entrar: su personaje está intacto.
            ReplayMod.LOG.error("No se ha podido volver de la repetición", e);
            player.connection.disconnect(Component.literal("La repetición ha fallado. Vuelve a entrar."));
        }
    }

    /** Devuelve al jugador a su mundo como si acabara de cruzar un portal, que es cuando se le vuelve a mandar todo. */
    private void restore() throws ReflectiveOperationException {
        watching.remove(player.getUUID(), this);
        ServerLevel level = player.level();
        MinecraftServer server = level.getServer();
        grace.put(player.getUUID(), server.getTickCount() + GRACE);
        var list = server.getPlayerList();
        player.connection.send(new ClientboundRespawnPacket(player.createCommonSpawnInfo(level), ClientboundRespawnPacket.KEEP_ALL_DATA));
        list.sendPlayerPermissionLevel(player);
        level.removePlayerImmediately(player, Entity.RemovalReason.CHANGED_DIMENSION);
        UNREMOVE.invoke(player);
        player.connection.teleport(PositionMoveRotation.of(player), Set.of());
        player.connection.resetPosition();
        level.addDuringTeleport(player);
        player.connection.send(new ClientboundPlayerAbilitiesPacket(player.getAbilities()));
        list.sendLevelInfo(player, level);
        list.sendAllPlayerInfo(player);
        player.connection.send(new ClientboundRemoveMobEffectPacket(player.getId(), MobEffects.NIGHT_VISION));
        list.sendActivePlayerEffects(player);
        player.connection.send(new ClientboundSetActionBarTextPacket(Component.empty()));
    }

    static void forget(ServerPlayer p) {
        watching.remove(p.getUUID());
        grace.remove(p.getUUID());
        hurt.remove(p.getUUID());
        loading.remove(p.getUUID());
    }

    static void closeAll() { for (Theater t : List.copyOf(watching.values())) t.close(); }
}
