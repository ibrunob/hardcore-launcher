package hcl.replay;

import hcl.replay.Recorder.Death;
import io.netty.buffer.ByteBuf;
import io.netty.buffer.Unpooled;
import java.io.BufferedInputStream;
import java.io.BufferedOutputStream;
import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;
import java.util.stream.Stream;
import java.util.zip.GZIPInputStream;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.core.RegistryAccess;
import net.minecraft.network.RegistryFriendlyByteBuf;
import net.minecraft.network.chat.Component;
import net.minecraft.network.chat.ComponentSerialization;
import net.minecraft.network.codec.StreamCodec;
import net.minecraft.network.protocol.Packet;
import net.minecraft.network.protocol.game.*;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.world.level.chunk.LevelChunk;
import net.minecraft.world.phys.Vec3;

/**
 * Las muertes guardadas en disco, en la carpeta «repeticiones» del servidor, que no se borra al cambiar de mundo.
 * Cada archivo lleva lo que se le mandaría a un jugador para verla: el trozo de mundo y, tic a tic, los actores.
 * Va escrito con los números internos de Minecraft, así que solo se puede ver con la misma versión.
 */
final class Archive {
    private static final Path DIR = Path.of("repeticiones");
    static final int CHUNKS = 4;
    private static final int FORMAT = 1, KEEP = 100;
    private static final ExecutorService disk = Executors.newSingleThreadExecutor(r -> new Thread(r, "hcl-replay"));

    /** Lo que hace falta para la lista. */
    record Info(int id, String version, String name, long when, String plain, byte[] message) {
        boolean playable() { return version.equals(version()); }
        Component text(RegistryAccess access) {
            if (playable()) try { return ComponentSerialization.TRUSTED_STREAM_CODEC.decode(buffer(message, access)); } catch (RuntimeException e) { /* se usa el texto simple */ }
            return Component.literal(plain);
        }
    }
    record Clip(Info info, String dimension, int seaLevel, boolean flat, Vec3 pos, List<Packet<?>> setup, List<List<List<Packet<?>>>> passes) {
        /** Sin el suelo de debajo, el juego se queda en «Cargando el terreno». */
        boolean hasGround() {
            BlockPos at = BlockPos.containing(pos);
            return setup.stream().anyMatch(p -> p instanceof ClientboundLevelChunkWithLightPacket c && c.x() == at.getX() >> 4 && c.z() == at.getZ() >> 4);
        }
    }

    private Archive() { }

    static String version() { return SharedConstants.getCurrentVersion().name(); }

    private static RegistryFriendlyByteBuf buffer(byte[] b, RegistryAccess access) { return new RegistryFriendlyByteBuf(Unpooled.wrappedBuffer(b), access); }

    private static StreamCodec<ByteBuf, Packet<? super ClientGamePacketListener>> codec(RegistryAccess access) {
        return GameProtocols.CLIENTBOUND_TEMPLATE.bind(RegistryFriendlyByteBuf.decorator(access)).codec();
    }

    // ---------- guardar ----------

    /** Hay que llamarlo en el momento en que acaba la grabación, con el mundo tal como quedó. */
    static void save(MinecraftServer server, Death d) throws ReflectiveOperationException {
        ServerLevel level = d.level;
        BlockPos at = BlockPos.containing(d.pos);
        int cx = at.getX() >> 4, cz = at.getZ() >> 4;
        List<Packet<?>> setup = new ArrayList<>();
        setup.add(server.clockManager().createFullSyncPacket());
        if (level.isRaining()) {
            setup.add(new ClientboundGameEventPacket(ClientboundGameEventPacket.START_RAINING, 0));
            setup.add(new ClientboundGameEventPacket(ClientboundGameEventPacket.RAIN_LEVEL_CHANGE, level.getRainLevel(1)));
            setup.add(new ClientboundGameEventPacket(ClientboundGameEventPacket.THUNDER_LEVEL_CHANGE, level.getThunderLevel(1)));
        }
        setup.add(new ClientboundGameEventPacket(ClientboundGameEventPacket.LEVEL_CHUNKS_LOAD_START, 0));
        setup.add(new ClientboundSetChunkCacheCenterPacket(cx, cz));
        for (int x = cx - CHUNKS; x <= cx + CHUNKS; x++) for (int z = cz - CHUNKS; z <= cz + CHUNKS; z++) {
            LevelChunk c = level.getChunkSource().getChunkNow(x, z);
            if (c != null) setup.add(new ClientboundLevelChunkWithLightPacket(c, level.getLightEngine(), null, null));
        }
        List<List<List<Packet<?>>>> passes = List.of(Player.film(server, d, false), Player.film(server, d, true));
        RegistryAccess access = server.registryAccess();
        String dimension = level.dimensionTypeRegistration().unwrapKey().orElseThrow().identifier().toString();
        int sea = level.getSeaLevel(); boolean flat = level.isFlat();
        long when = System.currentTimeMillis();
        disk.execute(() -> {
            try { write(d, when, dimension, sea, flat, setup, passes, access); }
            catch (Exception | LinkageError e) { ReplayMod.LOG.error("No se ha podido guardar la muerte de {}", d.name, e); }
        });
    }

    private static void write(Death d, long when, String dimension, int sea, boolean flat, List<Packet<?>> setup, List<List<List<Packet<?>>>> passes, RegistryAccess access) throws IOException {
        Files.createDirectories(DIR);
        List<Integer> ids = ids();
        int id = ids.isEmpty() ? 1 : ids.get(ids.size() - 1) + 1;
        Path tmp = DIR.resolve(id + ".tmp");
        var codec = codec(access);
        try (DataOutputStream out = new DataOutputStream(new BufferedOutputStream(new GZIPOutputStream(Files.newOutputStream(tmp), 1 << 16), 1 << 16))) {
            out.writeInt(FORMAT);
            out.writeUTF(version());
            out.writeUTF(d.name);
            out.writeLong(when);
            out.writeUTF(d.message.getString());
            RegistryFriendlyByteBuf b = new RegistryFriendlyByteBuf(Unpooled.buffer(), access);
            ComponentSerialization.TRUSTED_STREAM_CODEC.encode(b, d.message);
            put(out, b);
            out.writeUTF(dimension); out.writeInt(sea); out.writeBoolean(flat);
            out.writeDouble(d.pos.x); out.writeDouble(d.pos.y); out.writeDouble(d.pos.z);
            put(out, codec, setup);
            out.writeInt(passes.size());
            for (var pass : passes) {
                out.writeInt(pass.size());
                for (var frame : pass) put(out, codec, frame);
            }
        }
        Files.move(tmp, file(id), StandardCopyOption.REPLACE_EXISTING);
        for (int i = 0; i <= ids.size() - KEEP; i++) Files.deleteIfExists(file(ids.get(i)));
        ReplayMod.LOG.info("hcl-replay guardada {}", id);
    }

    private static void put(DataOutputStream out, ByteBuf b) throws IOException {
        out.writeInt(b.readableBytes());
        b.getBytes(b.readerIndex(), out, b.readableBytes());
    }

    @SuppressWarnings("unchecked")
    private static void put(DataOutputStream out, StreamCodec<ByteBuf, Packet<? super ClientGamePacketListener>> codec, List<Packet<?>> packets) throws IOException {
        out.writeInt(packets.size());
        ByteBuf b = Unpooled.buffer();
        for (Packet<?> p : packets) { b.clear(); codec.encode(b, (Packet<? super ClientGamePacketListener>) p); put(out, b); }
    }

    /** Al parar el servidor puede quedar una a medio escribir. */
    static void close() {
        disk.shutdown();
        try { disk.awaitTermination(30, TimeUnit.SECONDS); } catch (InterruptedException e) { Thread.currentThread().interrupt(); }
    }

    // ---------- leer ----------

    private static Path file(int id) { return DIR.resolve(id + ".muerte"); }

    /** De la más antigua a la más reciente. */
    static List<Integer> ids() throws IOException {
        if (!Files.isDirectory(DIR)) return List.of();
        try (Stream<Path> s = Files.list(DIR)) {
            return s.map(p -> p.getFileName().toString()).filter(n -> n.matches("\\d{1,9}\\.muerte")).map(n -> Integer.parseInt(n.substring(0, n.indexOf('.')))).sorted().toList();
        }
    }

    private static DataInputStream open(int id) throws IOException {
        return new DataInputStream(new BufferedInputStream(new GZIPInputStream(Files.newInputStream(file(id)), 1 << 16), 1 << 16));
    }

    static Info info(int id) throws IOException { try (DataInputStream in = open(id)) { return info(id, in); } }

    private static Info info(int id, DataInputStream in) throws IOException {
        if (in.readInt() != FORMAT) throw new IOException("Formato desconocido");
        return new Info(id, in.readUTF(), in.readUTF(), in.readLong(), in.readUTF(), in.readNBytes(in.readInt()));
    }

    static Clip load(int id, RegistryAccess access) throws IOException {
        var codec = codec(access);
        try (DataInputStream in = open(id)) {
            Info info = info(id, in);
            if (!info.playable()) throw new IOException("De otra versión");
            String dimension = in.readUTF(); int sea = in.readInt(); boolean flat = in.readBoolean();
            Vec3 pos = new Vec3(in.readDouble(), in.readDouble(), in.readDouble());
            List<Packet<?>> setup = packets(in, codec);
            List<List<List<Packet<?>>>> passes = new ArrayList<>();
            for (int n = in.readInt(); n > 0; n--) {
                List<List<Packet<?>>> pass = new ArrayList<>();
                for (int f = in.readInt(); f > 0; f--) pass.add(packets(in, codec));
                passes.add(pass);
            }
            return new Clip(info, dimension, sea, flat, pos, setup, passes);
        }
    }

    private static List<Packet<?>> packets(DataInputStream in, StreamCodec<ByteBuf, Packet<? super ClientGamePacketListener>> codec) throws IOException {
        List<Packet<?>> out = new ArrayList<>();
        for (int n = in.readInt(); n > 0; n--) out.add(codec.decode(Unpooled.wrappedBuffer(in.readNBytes(in.readInt()))));
        return out;
    }

    static ExecutorService disk() { return disk; }
}
