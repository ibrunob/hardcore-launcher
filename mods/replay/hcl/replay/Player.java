package hcl.replay;

import hcl.replay.Recorder.BlockChange;
import hcl.replay.Recorder.Death;
import hcl.replay.Recorder.Frame;
import hcl.replay.Recorder.Snap;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Optional;
import java.util.Set;
import java.util.UUID;
import net.minecraft.ChatFormatting;
import net.minecraft.core.BlockPos;
import net.minecraft.network.chat.Component;
import net.minecraft.network.protocol.Packet;
import net.minecraft.network.protocol.game.*;
import net.minecraft.network.syncher.EntityDataAccessor;
import net.minecraft.network.syncher.SynchedEntityData;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.util.Mth;
import net.minecraft.world.damagesource.DamageSource;
import net.minecraft.world.effect.MobEffectInstance;
import net.minecraft.world.effect.MobEffects;
import net.minecraft.world.entity.Avatar;
import net.minecraft.world.entity.Display;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.EntityTypes;
import net.minecraft.world.entity.PositionPath;
import net.minecraft.world.entity.decoration.Mannequin;
import net.minecraft.world.item.component.ResolvableProfile;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.ClipContext;
import net.minecraft.world.level.GameType;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.material.FluidState;
import net.minecraft.world.phys.HitResult;
import net.minecraft.world.phys.Vec3;
import net.minecraft.world.phys.shapes.CollisionContext;

/**
 * Pone las muertes a todos los jugadores, una y otra vez, hasta que se vayan al mundo nuevo.
 * Los actores solo existen en la pantalla de cada uno: en el servidor no se crea nada y el mundo se queda congelado.
 */
public final class Player {
    private static final int SETTLE = 30, CAMERA = -1_000_000, RANGE = 64;
    private static final double DISTANCE = 5;

    private static Player current;
    public static boolean active() { return current != null; }

    private final MinecraftServer server;
    private final List<Death> clips;
    private final Set<ServerPlayer> ready = new HashSet<>(); // por instancia: al reaparecer se crea otra
    private final Map<Integer, Snap> alive = new HashMap<>();
    private final Entity dummy;
    private final List<SynchedEntityData.DataValue<?>> cameraData;
    private List<Packet<?>> tape; // si no es null, no se le manda a nadie: se apunta aquí
    private int clip = 0, pass = 0, wait = SETTLE, frame = -1, ticks = 0;
    private boolean firstPerson, camInside;
    private Vec3 cam; private float camYaw, camPitch, side;
    private final Map<BlockPos, BlockState> shown = new HashMap<>(); // bloques que en pantalla no son los del mundo

    private Player(MinecraftServer server, List<Death> clips) throws ReflectiveOperationException {
        this.server = server;
        this.clips = clips;
        Display.ItemDisplay d = new Display.ItemDisplay(EntityTypes.ITEM_DISPLAY, clips.get(0).level);
        d.getEntityData().set(accessor(Display.class, "DATA_POS_ROT_INTERPOLATION_DURATION_ID"), 2); // movimiento suave
        cameraData = d.getEntityData().getNonDefaultValues();
        dummy = d;
    }

    static boolean start(MinecraftServer server) throws ReflectiveOperationException {
        if (current != null) return true;
        List<Death> clips = Recorder.take();
        if (clips.isEmpty()) return false;
        Theater.closeAll();
        Player p = new Player(server, clips);
        Recorder.on = false;
        server.tickRateManager().setFrozen(true);
        current = p;
        return true;
    }

    /** Lo que habría que mandarle a alguien, tic a tic, para que vea esta muerte desde fuera o por los ojos de la víctima. */
    static List<List<Packet<?>>> film(MinecraftServer server, Death d, boolean firstPerson) throws ReflectiveOperationException {
        Player p = new Player(server, List.of(d));
        List<List<Packet<?>>> out = new ArrayList<>();
        p.pass = firstPerson ? 1 : 0;
        p.tape = new ArrayList<>();
        p.begin(d);
        for (p.frame = 0; p.frame < d.frames.size(); p.frame++) {
            p.show(d, d.frames.get(p.frame));
            out.add(p.tape);
            p.tape = new ArrayList<>();
        }
        for (int i = 0; i < 15; i++) out.add(List.of()); // se deja respirar el último instante
        p.clear();
        out.add(p.tape);
        return out;
    }

    static void stop() {
        if (current == null) return;
        current.server.tickRateManager().setFrozen(false);
        current = null;
    }

    static void tickCurrent() throws ReflectiveOperationException { if (current != null) current.tick(); }

    @SuppressWarnings("unchecked")
    private static <T> EntityDataAccessor<T> accessor(Class<?> c, String name) throws ReflectiveOperationException {
        Field f = c.getDeclaredField(name);
        f.setAccessible(true);
        return (EntityDataAccessor<T>) f.get(null);
    }

    // ---------- espectadores ----------

    private List<ServerPlayer> viewers() { return new ArrayList<>(ready); }

    private void send(Packet<?> p) {
        if (tape != null) tape.add(p);
        else for (ServerPlayer v : ready) v.connection.send(p);
    }

    private void gather() {
        List<ServerPlayer> online = server.getPlayerList().getPlayers();
        ready.removeIf(v -> !online.contains(v));
        for (ServerPlayer p : new ArrayList<>(online)) {
            if (ready.contains(p)) continue;
            // A quien acaba de morir se le quita la pantalla de «Has muerto» como si pulsara el botón.
            if (p.getHealth() <= 0) p.connection.handleClientCommand(new ServerboundClientCommandPacket(ServerboundClientCommandPacket.Action.PERFORM_RESPAWN));
            for (ServerPlayer q : server.getPlayerList().getPlayers()) if (q.getUUID().equals(p.getUUID())) p = q;
            p.stopRiding();
            p.closeContainer();
            p.setGameMode(GameType.SPECTATOR);
            p.addEffect(new MobEffectInstance(MobEffects.NIGHT_VISION, -1, 0, false, false, false)); // en una cueva no se vería nada
            seat(p);
            ready.add(p);
        }
    }

    /** El cuerpo del espectador se queda bajo tierra, cerca, para que se carguen los trozos de mundo que hacen falta. */
    private void seat(ServerPlayer p) {
        Death d = clips.get(clip);
        double y = Math.max(d.level.getMinY(), d.pos.y - 25);
        p.teleportTo(d.level, d.pos.x, y, d.pos.z, Set.of(), 0, 0, true);
    }

    private void hideReal() {
        List<Integer> ids = new ArrayList<>();
        for (Entity e : clips.get(clip).level.getAllEntities()) ids.add(e.getId());
        for (ServerPlayer v : ready) {
            int[] others = ids.stream().filter(i -> i != v.getId()).mapToInt(i -> i).toArray();
            if (others.length > 0) v.connection.send(new ClientboundRemoveEntitiesPacket(others));
        }
    }

    // ---------- reproducción ----------

    private void tick() throws ReflectiveOperationException {
        gather();
        if (ready.isEmpty()) return;
        Death d = clips.get(clip);
        if (ticks++ % 20 == 0) {
            // El mundo está congelado en el servidor, pero en pantalla los actores tienen que moverse.
            send(new ClientboundTickingStatePacket(20, false));
            send(new ClientboundSetActionBarTextPacket(Component.literal("\u25B6 REPETICI\u00D3N \u00B7 As\u00ED muri\u00F3 " + d.name).withStyle(ChatFormatting.RED, ChatFormatting.BOLD)));
        }
        if (wait > 0) { if (--wait == 0) begin(d); return; }
        if (++frame < d.frames.size()) { show(d, d.frames.get(frame)); return; }
        if (frame < d.frames.size() + 15) return; // se deja respirar el último instante
        end();
    }

    private void begin(Death d) {
        hideReal();
        // Bloques como estaban al principio.
        shown.clear();
        for (Frame f : d.frames) for (BlockChange b : f.blocks) if (near(d, b)) shown.putIfAbsent(b.pos(), b.before());
        shown.forEach((pos, state) -> send(new ClientboundBlockUpdatePacket(pos, state)));

        cam = null;
        side = 0;
        frame = -1;
        firstPerson = pass % 2 == 1;
        camInside = false;
    }

    private void end() {
        clear();
        frame = -1;
        int old = clip;
        if (++clip >= clips.size()) {
            clip = 0;
            if (pass++ == 0) ReplayMod.LOG.info("hcl-replay vista");
        }
        wait = 5;
        if (clips.get(clip).level != clips.get(old).level || clips.get(clip).pos.distanceTo(clips.get(old).pos) > 32) {
            for (ServerPlayer v : viewers()) seat(v);
            wait = SETTLE;
        }
    }

    private void clear() {
        int[] ids = new int[alive.size() + 1];
        int i = 0;
        for (int id : alive.keySet()) ids[i++] = fake(id);
        ids[i] = CAMERA;
        alive.clear();
        send(new ClientboundRemoveEntitiesPacket(ids));
    }

    private static boolean near(Death d, BlockChange b) { return b.level() == d.level && b.pos().closerToCenterThan(d.pos, RANGE); }
    private static int fake(int id) { return CAMERA - 1 - id; }
    private Entity as(int id) { dummy.setId(id); return dummy; }

    private void show(Death d, Frame f) throws ReflectiveOperationException {
        for (BlockChange b : f.blocks) if (near(d, b)) {
            shown.put(b.pos(), b.after());
            send(new ClientboundBlockUpdatePacket(b.pos(), b.after()));
        }

        Map<Integer, Snap> present = new HashMap<>();
        for (Snap s : f.entities.getOrDefault(d.level, List.of())) if (s.pos().closerThan(d.pos, RANGE)) present.put(s.id(), s);
        Snap subject = present.get(d.entity);

        // Antes de tocar a los actores: si el protagonista desaparece, la cámara no puede quedarse dentro de él.
        camera(d, subject);

        List<Integer> gone = new ArrayList<>();
        for (int id : alive.keySet()) if (!present.containsKey(id)) gone.add(id);
        for (int id : gone) alive.remove(id);
        if (!gone.isEmpty()) send(new ClientboundRemoveEntitiesPacket(gone.stream().mapToInt(Player::fake).toArray()));

        for (Snap s : present.values()) actor(d, alive.put(s.id(), s), s);
        if (firstPerson && !camInside && subject != null) { send(new ClientboundSetCameraPacket(as(fake(subject.id())))); camInside = true; }

        for (Packet<?> p : f.packets.getOrDefault(d.player, List.of())) {
            if (p instanceof ClientboundSoundEntityPacket e) {
                Snap from = present.get(e.getId());
                if (from != null) send(new ClientboundSoundPacket(e.getSound(), e.getSource(), from.pos().x, from.pos().y, from.pos().z, e.getVolume(), e.getPitch(), e.getSeed()));
            }
            else send(p);
        }
    }

    private void actor(Death d, Snap old, Snap s) throws ReflectiveOperationException {
        int id = fake(s.id());
        if (old == null) {
            EntityType<?> type = s.profile() != null ? EntityTypes.MANNEQUIN : s.type();
            send(new ClientboundAddEntityPacket(id, UUID.randomUUID(), s.pos().x, s.pos().y, s.pos().z, s.pitch(), s.yaw(), type, s.spawnData(), Vec3.ZERO, s.head()));
            if (s.profile() != null) send(new ClientboundSetEntityDataPacket(id, costume(d, s)));
        }
        else if (!old.pos().equals(s.pos()) || old.yaw() != s.yaw() || old.pitch() != s.pitch() || old.head() != s.head() || old.onGround() != s.onGround())
            send(new ClientboundEntityPositionSyncPacket(id, PositionPath.of(s.pos()), s.yaw(), s.pitch(), s.head(), s.onGround()));

        if (old == null || old.data() != s.data()) {
            List<SynchedEntityData.DataValue<?>> data = s.data();
            if (s.profile() != null) data = data.stream().filter(v -> v.id() <= lastShared && v.id() != nameId && v.id() != nameVisibleId).toList();
            if (!data.isEmpty()) send(new ClientboundSetEntityDataPacket(id, new ArrayList<>(data)));
        }
        if (!s.equipment().isEmpty() && (old == null || old.equipment() != s.equipment())) send(new ClientboundSetEquipmentPacket(id, s.equipment()));
        if (s.swing() != null) send(new ClientboundSwingAnimationPacket(as(id), s.swing().hand(), s.swing().animation()));
        if (s.hurt() != null) {
            DamageSource h = s.hurt();
            send(new ClientboundDamageEventPacket(id, h.typeHolder(), 0, 0, Optional.ofNullable(h.getSourcePosition())));
        }
    }

    // ---------- jugadores como maniquíes ----------

    /** Los datos hasta este número son comunes a jugadores y maniquíes; los siguientes significan otra cosa en cada uno. */
    private static final int lastShared, nameId, nameVisibleId;
    static {
        try {
            lastShared = Math.max(accessor(Avatar.class, "DATA_PLAYER_MAIN_HAND").id(), accessor(Avatar.class, "DATA_PLAYER_MODE_CUSTOMISATION").id());
            nameId = accessor(Entity.class, "DATA_CUSTOM_NAME").id();
            nameVisibleId = accessor(Entity.class, "DATA_CUSTOM_NAME_VISIBLE").id();
        }
        catch (ReflectiveOperationException e) { throw new IllegalStateException(e); }
    }

    private List<SynchedEntityData.DataValue<?>> costume(Death d, Snap s) throws ReflectiveOperationException {
        Mannequin m = new Mannequin(EntityTypes.MANNEQUIN, d.level);
        m.getEntityData().set(accessor(Mannequin.class, "DATA_PROFILE"), ResolvableProfile.createResolved(s.profile()));
        Method hide = Mannequin.class.getDeclaredMethod("setHideDescription", boolean.class);
        hide.setAccessible(true);
        hide.invoke(m, true);
        m.setCustomName(Component.literal(s.profile().name()));
        m.setCustomNameVisible(true);
        List<SynchedEntityData.DataValue<?>> data = m.getEntityData().getNonDefaultValues();
        return data == null ? List.of() : data;
    }

    // ---------- cámara ----------

    /** Cuánto se puede alejar la cámara en esa dirección sin meterse en una pared. */
    private double reach(Death d, Vec3 eyes, float yaw, float pitch) {
        Vec3 to = eyes.add(Vec3.directionFromRotation(pitch, yaw).scale(-DISTANCE));
        HitResult wall = new Screen(d).clip(new ClipContext(eyes, to, ClipContext.Block.VISUAL, ClipContext.Fluid.NONE, CollisionContext.empty()));
        return wall.getType() == HitResult.Type.MISS ? DISTANCE : Math.max(0.3, wall.getLocation().distanceTo(eyes) - 0.3);
    }

    /** En un sitio estrecho, elige el lado con más hueco, y solo cambia si se gana bastante. */
    private void aim(Death d, Vec3 eyes, float yaw, float pitch) {
        double best = reach(d, eyes, yaw + side, pitch);
        if (best >= 2.5) return;
        best += 1;
        float choice = side;
        for (int a : new int[] {0, 30, -30, 60, -60, 90, -90, 135, -135, 180}) {
            double r = reach(d, eyes, yaw + a, pitch);
            if (r > best) { best = r; choice = a; }
        }
        side = choice;
    }

    /** El mundo tal como se está viendo en la repetición. */
    private final class Screen implements BlockGetter {
        private final Death d;
        Screen(Death d) { this.d = d; }
        @Override public BlockState getBlockState(BlockPos p) { BlockState s = shown.get(p); return s != null ? s : d.level.getBlockState(p); }
        @Override public FluidState getFluidState(BlockPos p) { return getBlockState(p).getFluidState(); }
        @Override public BlockEntity getBlockEntity(BlockPos p) { return null; }
        @Override public int getHeight() { return d.level.getHeight(); }
        @Override public int getMinY() { return d.level.getMinY(); }
    }

    /** Desde detrás y algo por encima del protagonista; en las pasadas pares, desde sus ojos. */
    private void camera(Death d, Snap s) {
        if (firstPerson && s != null) {
            cam = s.pos().add(0, s.eyes(), 0); camYaw = s.head(); camPitch = s.pitch();
        }
        else if (s != null) {
            Vec3 eyes = s.pos().add(0, Math.max(s.eyes(), 1), 0);
            float pitch = Math.clamp(s.pitch() * 0.5f + 15, -20f, 60f);
            aim(d, eyes, s.head(), pitch);
            if (cam == null) { camYaw = s.head() + side; camPitch = pitch; }
            else { camYaw += Mth.wrapDegrees(s.head() + side - camYaw) * 0.15f; camPitch += (pitch - camPitch) * 0.15f; }
            cam = eyes.add(Vec3.directionFromRotation(camPitch, camYaw).scale(-reach(d, eyes, camYaw, camPitch)));
        }
        if (cam == null) { cam = d.pos.add(0, 4, 0); camPitch = 60; }

        if (frame == 0) {
            send(new ClientboundAddEntityPacket(CAMERA, UUID.randomUUID(), cam.x, cam.y, cam.z, camPitch, camYaw, EntityTypes.ITEM_DISPLAY, 0, Vec3.ZERO, camYaw));
            send(new ClientboundSetEntityDataPacket(CAMERA, cameraData));
            send(new ClientboundSetCameraPacket(as(CAMERA)));
        }
        else send(new ClientboundEntityPositionSyncPacket(CAMERA, PositionPath.of(cam), camYaw, camPitch, camYaw, false));
        if (camInside && s == null) { send(new ClientboundSetCameraPacket(as(CAMERA))); camInside = false; }
    }
}
