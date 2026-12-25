package hcl.sharedlife;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import net.fabricmc.api.ModInitializer;
import net.fabricmc.fabric.api.entity.event.v1.ServerLivingEntityEvents;
import net.fabricmc.fabric.api.event.lifecycle.v1.ServerLifecycleEvents;
import net.fabricmc.fabric.api.event.lifecycle.v1.ServerTickEvents;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.damagesource.DamageSource;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.entity.decoration.ArmorStand;
import net.minecraft.world.level.storage.LevelResource;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * Todos los que están jugando tienen la misma barra de vida. Solo actúa si el servidor arranca con -Dhcl.vida=compartida.
 * Cada golpe o cura cambia la vida de todos en el acto, así que el siguiente del mismo tic ya cuenta con ella y Minecraft
 * decide como siempre quién muere, de qué, o si lo salva un tótem. La absorción es de cada uno.
 */
public final class SharedLife implements ModInitializer {
    private static final Logger LOG = LoggerFactory.getLogger("hcl-vida");
    /** Medio segundo: lo que Minecraft protege a cualquiera después de un golpe. */
    private static final int CALM = 10;
    private static final String FILE = "hcl-vida.txt";

    private static boolean on, seen, syncing;
    /** La vida común. NaN mientras no se sepa: vale la del primero que entre. */
    private static float pool = Float.NaN;
    private static List<ServerPlayer> team = List.of();
    private static ServerPlayer eater, hit;
    private static int now, safeUntil, noticed;
    /** Lo que se ha curado cada uno en este tic. */
    private static final Map<UUID, Float> healed = new HashMap<>();

    @Override
    public void onInitialize() {
        if (!"compartida".equals(System.getProperty("hcl.vida"))) return;
        ServerLifecycleEvents.SERVER_STARTED.register(SharedLife::start);
        ServerLifecycleEvents.AFTER_SAVE.register((s, flush, force) -> save(s));
        ServerTickEvents.END_SERVER_TICK.register(SharedLife::tick);
        // Una explosión que mata a uno no puede seguir con los demás, que acaban de recuperar la vida.
        ServerLivingEntityEvents.ALLOW_DAMAGE.register((e, source, amount) -> !on || now >= safeUntil || !(e instanceof ServerPlayer p) || !team.contains(p));
        ServerLivingEntityEvents.AFTER_DAMAGE.register((e, source, base, taken, blocked) -> { if (on && e == hit) notice(source); });
        ServerLivingEntityEvents.AFTER_DEATH.register((e, source) -> { if (on && e instanceof ServerPlayer p) died(p); });
    }

    private static void start(MinecraftServer server) {
        try {
            new ArmorStand(server.overworld(), 0, 0, 0); // al crearse se pone la vida, y así se sabe si el filtro funciona
            if (!seen) { LOG.error("hcl-vida error: no funciona con esta versión de Minecraft"); return; }
            Path f = file(server);
            if (Files.exists(f)) pool = Float.parseFloat(Files.readString(f).trim());
        }
        catch (IOException | RuntimeException | LinkageError e) { LOG.warn("No se sabe qué vida tenía el equipo", e); }
        if (!seen) return;
        on = true;
        LOG.info("hcl-vida lista");
    }

    private static Path file(MinecraftServer server) { return server.getWorldPath(LevelResource.ROOT).resolve(FILE); }

    /** Va con el mundo: si no, valdría la de quien entrara primero, aunque se hubiera ido antes que los demás. */
    private static void save(MinecraftServer server) {
        if (!on) return;
        try { Files.writeString(file(server), Float.toString(pool)); }
        catch (IOException e) { LOG.warn("No se ha podido guardar la vida del equipo", e); }
    }

    /** Sin vida compartida se puede seguir jugando; lo que no puede pasar es que tire el servidor. */
    private static void fail(Throwable e) {
        on = false;
        syncing = false;
        LOG.error("hcl-vida error", e);
    }

    private static boolean playing(ServerPlayer p) { return p.gameMode.isSurvival() && p.isAlive() && !p.hasDisconnected(); }

    /** La barra llega hasta donde llegue la del que más vida pueda tener. */
    private static float full() {
        float max = 0;
        for (ServerPlayer p : team) if (playing(p)) max = Math.max(max, p.getMaxHealth());
        return max;
    }

    // ---------- lo que llaman los mixins ----------

    /** Alguien va a pasar a tener esta vida. Devuelve la que le toca. */
    public static float change(LivingEntity e, float health) {
        seen = true;
        if (!on || syncing || !(e instanceof ServerPlayer p) || !team.contains(p) || !p.gameMode.isSurvival()) return health;
        try { return change(p, health); }
        catch (RuntimeException | LinkageError x) { fail(x); return health; }
    }

    public static void eating(ServerPlayer p) { eater = on && p != null && team.contains(p) ? p : null; }
    public static int eaters() { return eater == null ? 1 : Math.max(1, team.size()); }

    // ---------- la barra común ----------

    private static float change(ServerPlayer p, float health) {
        float old = p.getHealth(), max = p.getMaxHealth();
        if (old > max && health == max) return health; // ha perdido vida máxima: es solo cosa suya
        if (pool <= 0) pool = Math.min(health, max); // lo ha salvado un tótem
        else if (health < old) { pool += health - old; hit = p; } // con todo el golpe, aunque se pase de lo que él tiene
        else heal(p, Math.min(health, max) - old);
        if (!(pool > 0)) return pool = 0; // muere solo él: los demás no se enteran hasta que Minecraft lo confirme
        pool = Math.min(pool, full());
        share(p);
        return Math.min(pool, max);
    }

    /**
     * Estar bien comido cura entre todos lo mismo que a uno solo. De lo demás, en un mismo tic cuenta lo del que más se cure:
     * una poción o un faro que alcanza a varios vale una vez.
     */
    private static void heal(ServerPlayer p, float amount) {
        if (amount <= 0) return;
        if (p == eater) { pool += amount / eaters(); return; }
        float before = healed.isEmpty() ? 0 : Collections.max(healed.values());
        healed.merge(p.getUUID(), amount, Float::sum);
        pool += Collections.max(healed.values()) - before;
    }

    private static void share(ServerPlayer except) {
        syncing = true;
        try {
            for (ServerPlayer p : team) {
                if (p == except || !playing(p)) continue;
                float mine = Math.min(pool, p.getMaxHealth());
                if (p.getHealth() != mine) p.setHealth(mine);
            }
        }
        finally { syncing = false; }
    }

    /** Los demás ven y oyen el golpe, sin retroceso. */
    private static void notice(DamageSource source) {
        hit = null;
        if (now < noticed + CALM) return;
        noticed = now;
        try { for (ServerPlayer p : team) if (playing(p) && p.hurtTime == 0) p.level().broadcastDamageEvent(p, source); }
        catch (RuntimeException | LinkageError e) { fail(e); }
    }

    private static void died(ServerPlayer dead) {
        if (!team.contains(dead)) return;
        try {
            team = team.stream().filter(p -> p != dead && playing(p)).toList();
            pool = team.isEmpty() ? Float.NaN : full();
            safeUntil = now + CALM;
            share(null);
        }
        catch (RuntimeException | LinkageError e) { fail(e); }
    }

    private static void tick(MinecraftServer server) {
        now = server.getTickCount();
        if (!on) return;
        try {
            healed.clear();
            hit = null;
            List<ServerPlayer> next = new ArrayList<>();
            for (ServerPlayer p : server.getPlayerList().getPlayers()) if (playing(p)) next.add(p);
            team = next;
            if (team.isEmpty()) return;
            if (!(pool > 0)) pool = team.get(0).getHealth();
            pool = Math.min(pool, full());
            share(null);
            // A quien estaba viendo una repetición no le ha llegado nada de lo que ha pasado mientras.
            if (now % 20 == 0) for (ServerPlayer p : team) p.resetSentInfo();
        }
        catch (RuntimeException | LinkageError e) { fail(e); }
    }
}
