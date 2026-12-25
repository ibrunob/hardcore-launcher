package hcl.replay;

import com.mojang.authlib.GameProfile;
import com.mojang.datafixers.util.Pair;
import java.lang.reflect.Field;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.IdentityHashMap;
import java.util.Iterator;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import net.minecraft.core.BlockPos;
import net.minecraft.network.chat.Component;
import net.minecraft.network.protocol.Packet;
import net.minecraft.network.protocol.game.ClientboundExplodePacket;
import net.minecraft.network.protocol.game.ClientboundLevelEventPacket;
import net.minecraft.network.protocol.game.ClientboundLevelParticlesPacket;
import net.minecraft.network.protocol.game.ClientboundSoundEntityPacket;
import net.minecraft.network.protocol.game.ClientboundSoundPacket;
import net.minecraft.network.syncher.SynchedEntityData;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.server.level.TicketType;
import net.minecraft.world.damagesource.DamageSource;
import net.minecraft.world.entity.Display;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.entity.decoration.HangingEntity;
import net.minecraft.world.entity.item.FallingBlockEntity;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.phys.Vec3;

/** Guarda en memoria los últimos segundos alrededor de cada jugador. Todo ocurre en el hilo del servidor. */
public final class Recorder {
    /** Una entidad en un instante. Las listas se comparten entre instantes mientras no cambien. */
    record Snap(int id, EntityType<?> type, GameProfile profile, int spawnData, Vec3 pos, float yaw, float pitch, float head, boolean onGround,
                float eyes, List<SynchedEntityData.DataValue<?>> data, List<Pair<EquipmentSlot, ItemStack>> equipment,
                LivingEntity.SwingDescription swing, DamageSource hurt) { }
    record BlockChange(ServerLevel level, BlockPos pos, BlockState before, BlockState after) { }
    static final class Frame {
        final int tick;
        final Map<ServerLevel, List<Snap>> entities = new HashMap<>();
        final List<BlockChange> blocks = new ArrayList<>();
        final Map<UUID, List<Packet<?>>> packets = new HashMap<>();
        Frame(int tick) { this.tick = tick; }
    }
    /** Una muerte y lo que pasó alrededor. */
    static final class Death {
        final UUID player; final String name; final int entity; final ServerLevel level; final Vec3 pos; final int tick;
        final Component message;
        List<Frame> frames;
        Death(ServerPlayer p, int tick) {
            player = p.getUUID(); name = p.getGameProfile().name(); entity = p.getId(); level = p.level(); pos = p.position(); this.tick = tick;
            message = cause != null ? cause : p.getCombatTracker().getDeathMessage();
        }
    }

    static final int BEFORE = 200, AFTER = 40, RANGE = 40, MAX_ENTITIES = 200, MAX_BLOCKS = 4000;

    private static final ArrayDeque<Frame> frames = new ArrayDeque<>();
    static final List<Death> deaths = new ArrayList<>();
    private static final Map<Integer, Last> last = new HashMap<>();
    private static Frame now;
    static boolean on;

    /** Lo último visto de una entidad, para no volver a copiar lo que sigue igual. */
    private static final class Last {
        Object[] values; List<SynchedEntityData.DataValue<?>> data;
        List<Pair<EquipmentSlot, ItemStack>> equipment = List.of();
        LivingEntity.SwingDescription swing; int hurtTime; int tick;
    }

    private static final Field ITEMS;
    static {
        try { ITEMS = SynchedEntityData.class.getDeclaredField("itemsById"); ITEMS.setAccessible(true); }
        catch (ReflectiveOperationException e) { throw new IllegalStateException(e); }
    }

    private Recorder() { }

    public static void block(ServerLevel level, BlockPos pos, BlockState before, BlockState after) {
        if (on && now != null && before != after && now.blocks.size() < MAX_BLOCKS && level.getServer().isSameThread())
            now.blocks.add(new BlockChange(level, pos.immutable(), before, after));
    }

    public static void packet(ServerPlayer player, Packet<?> p) {
        if (!on || now == null || player == null) return;
        if (p instanceof ClientboundSoundPacket || p instanceof ClientboundSoundEntityPacket || p instanceof ClientboundExplodePacket
            || p instanceof ClientboundLevelEventPacket || p instanceof ClientboundLevelParticlesPacket) {
            if (player.level().getServer().isSameThread()) now.packets.computeIfAbsent(player.getUUID(), k -> new ArrayList<>()).add(p);
        }
    }

    private static Component cause;

    /** Justo antes de morir: después Minecraft ya ha olvidado la causa. */
    static void dying(ServerPlayer p) { cause = p.getCombatTracker().getDeathMessage(); }

    static void died(ServerPlayer p) {
        if (on && now != null) {
            deaths.add(new Death(p, now.tick));
            // Al segundo de morir Minecraft quita al jugador y, si no hay nadie más cerca, descarga la zona antes de que se
            // acabe de grabar. Dos trozos de más, para que las criaturas de alrededor también sigan moviéndose.
            p.level().getChunkSource().addTicketWithRadius(TicketType.PORTAL, p.chunkPosition(), Archive.CHUNKS + 2);
        }
        cause = null;
    }

    /** Cierra el instante actual y abre el siguiente. */
    static void tick(MinecraftServer server) throws ReflectiveOperationException {
        int tick = now == null ? 0 : now.tick;
        if (now != null) {
            capture(server, now);
            frames.addLast(now);
            while (frames.size() > BEFORE + AFTER + 1) frames.removeFirst();
            for (Death d : deaths) if (d.frames == null && now.tick >= d.tick + AFTER) {
                cut(d);
                // Que no se pueda guardar no debe impedir que se vea ahora.
                try { Archive.save(server, d); } catch (Exception | LinkageError e) { ReplayMod.LOG.error("No se ha podido guardar la muerte de {}", d.name, e); }
            }
            while (deaths.size() > 4) deaths.remove(0);
        }
        now = new Frame(tick + 1);
        if (tick % 200 == 0) last.values().removeIf(l -> l.tick < tick - 200);
    }

    private static void cut(Death d) {
        d.frames = new ArrayList<>();
        for (Frame f : frames) if (f.tick >= d.tick - BEFORE && f.tick <= d.tick + AFTER) d.frames.add(f);
    }

    /** Las muertes recientes, ya recortadas. */
    static List<Death> take() {
        List<Death> out = new ArrayList<>();
        for (Death d : deaths) {
            if (now.tick - d.tick > 1200) continue;
            if (d.frames == null) cut(d);
            if (!d.frames.isEmpty()) out.add(d);
        }
        deaths.clear();
        frames.clear();
        last.clear();
        return out;
    }

    static boolean pending() {
        for (Death d : deaths) if (d.frames == null) return true;
        return false;
    }

    private static void capture(MinecraftServer server, Frame f) throws ReflectiveOperationException {
        Map<ServerLevel, Set<Entity>> found = new HashMap<>();
        for (ServerPlayer p : server.getPlayerList().getPlayers()) {
            if (p.isSpectator()) continue;
            Set<Entity> set = found.computeIfAbsent(p.level(), k -> Collections.newSetFromMap(new IdentityHashMap<>()));
            if (!p.isRemoved()) set.add(p);
            List<Entity> near = p.level().getEntities((Entity) null, p.getBoundingBox().inflate(RANGE, RANGE / 2.0, RANGE),
                e -> !(e instanceof Display) && !(e instanceof ServerPlayer s && s.isSpectator()));
            if (near.size() > MAX_ENTITIES) {
                near = new ArrayList<>(near);
                near.sort((a, b) -> Double.compare(a.distanceToSqr(p), b.distanceToSqr(p)));
                near = near.subList(0, MAX_ENTITIES);
            }
            set.addAll(near);
        }
        for (var e : found.entrySet()) {
            List<Snap> snaps = new ArrayList<>(e.getValue().size());
            for (Entity x : e.getValue()) snaps.add(snap(x, f.tick));
            f.entities.put(e.getKey(), snaps);
        }
    }

    private static Snap snap(Entity e, int tick) throws ReflectiveOperationException {
        Last l = last.computeIfAbsent(e.getId(), k -> new Last());
        boolean seen = l.tick == tick - 1;
        l.tick = tick;

        // No basta con lo que difiere del valor inicial: agacharse y volver a levantarse también es un cambio.
        SynchedEntityData.DataItem<?>[] items = (SynchedEntityData.DataItem<?>[]) ITEMS.get(e.getEntityData());
        boolean same = l.values != null && l.values.length == items.length;
        for (int i = 0; same && i < items.length; i++) same = items[i].getValue() == l.values[i];
        if (!same) {
            l.values = new Object[items.length];
            l.data = new ArrayList<>(items.length);
            for (int i = 0; i < items.length; i++) { l.values[i] = items[i].getValue(); l.data.add(items[i].value()); }
        }

        LivingEntity.SwingDescription swing = null;
        DamageSource hurt = null;
        float head = e.getYRot();
        if (e instanceof LivingEntity v) {
            head = v.getYHeadRot();
            boolean changed = l.equipment.isEmpty();
            for (var old : l.equipment) if (!ItemStack.matches(old.getSecond(), v.getItemBySlot(old.getFirst()))) { changed = true; break; }
            if (changed) {
                l.equipment = new ArrayList<>();
                for (EquipmentSlot s : EquipmentSlot.values()) l.equipment.add(Pair.of(s, v.getItemBySlot(s).copy()));
            }
            LivingEntity.SwingDescription current = v.getCurrentSwing();
            if (seen && current != null && current != l.swing) swing = current;
            l.swing = current;
            if (seen && v.hurtTime > l.hurtTime) hurt = v.getLastDamageSource();
            l.hurtTime = v.hurtTime;
        }
        int spawn = e instanceof FallingBlockEntity b ? Block.getId(b.getBlockState()) : e instanceof HangingEntity h ? h.getDirection().get3DDataValue() : 0;
        return new Snap(e.getId(), e.getType(), e instanceof ServerPlayer p ? p.getGameProfile() : null, spawn, e.position(), e.getYRot(), e.getXRot(), head,
            e.onGround(), e.getEyeHeight(), l.data, l.equipment, swing, hurt);
    }
}
