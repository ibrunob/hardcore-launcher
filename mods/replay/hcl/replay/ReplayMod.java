package hcl.replay;

import io.netty.buffer.ByteBuf;
import io.netty.buffer.ByteBufUtil;
import io.netty.buffer.Unpooled;
import java.util.Map;
import net.fabricmc.api.ModInitializer;
import net.fabricmc.fabric.api.command.v2.CommandRegistrationCallback;
import net.fabricmc.fabric.api.entity.event.v1.ServerLivingEntityEvents;
import net.fabricmc.fabric.api.event.lifecycle.v1.ServerLifecycleEvents;
import net.fabricmc.fabric.api.event.lifecycle.v1.ServerTickEvents;
import net.fabricmc.fabric.api.networking.v1.ServerPlayConnectionEvents;
import net.minecraft.commands.CommandPermissionLevels;
import net.minecraft.commands.Commands;
import net.minecraft.network.RegistryFriendlyByteBuf;
import net.minecraft.network.protocol.common.ClientboundTransferPacket;
import net.minecraft.network.protocol.game.GameProtocols;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerPlayer;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * Graba los últimos segundos de cada jugador y, cuando el launcher lo pide, pone a todos la muerte que acaba de ocurrir.
 * Cada muerte queda además guardada y se puede volver a ver con «/muertes».
 * El launcher sigue lo que pasa por estos mensajes: «hcl-replay lista», «empieza», «vista», «error» y «traslado».
 */
public final class ReplayMod implements ModInitializer {
    static final Logger LOG = LoggerFactory.getLogger("hcl-replay");
    private static boolean wanted;

    @Override
    public void onInitialize() {
        ServerLifecycleEvents.SERVER_STARTED.register(s -> { Recorder.on = true; LOG.info("hcl-replay lista"); tellTransfer(s); });
        ServerLivingEntityEvents.AFTER_DEATH.register((e, source) -> { if (e instanceof ServerPlayer p) Recorder.died(p); });
        ServerLivingEntityEvents.ALLOW_DEATH.register((e, source, amount) -> { if (e instanceof ServerPlayer p) Recorder.dying(p); return true; });
        ServerLivingEntityEvents.ALLOW_DAMAGE.register((e, source, amount) -> Theater.allowDamage(e));
        ServerPlayConnectionEvents.DISCONNECT.register((handler, s) -> Theater.forget(handler.player));
        ServerLifecycleEvents.SERVER_STOPPED.register(s -> Archive.close());
        ServerTickEvents.END_SERVER_TICK.register(ReplayMod::tick);
        CommandRegistrationCallback.EVENT.register((dispatcher, context, selection) -> dispatcher.register(
            Commands.literal("hclreplay").requires(Commands.hasPermission(CommandPermissionLevels.LEVEL_OWNERS)).executes(c -> { wanted = true; return 1; })));
        CommandRegistrationCallback.EVENT.register((dispatcher, context, selection) -> dispatcher.register(Theater.command()));
    }

    /**
     * La orden de traslado tal como viaja por la red, con el puerto 40000. El launcher de cada jugador le pone el suyo
     * y se la da él mismo si este servidor se cae.
     */
    private static void tellTransfer(MinecraftServer server) {
        try {
            ByteBuf b = Unpooled.buffer();
            GameProtocols.CLIENTBOUND_TEMPLATE.bind(RegistryFriendlyByteBuf.decorator(server.registryAccess())).codec().encode(b, new ClientboundTransferPacket("127.0.0.1", 40000, Map.of()));
            LOG.info("hcl-replay traslado {}", ByteBufUtil.hexDump(b));
        }
        catch (RuntimeException | LinkageError e) { LOG.warn("No se sabe trasladar jugadores en esta version", e); }
    }

    private static void tick(MinecraftServer server) {
        try {
            if (Recorder.on) Recorder.tick(server);
            if (wanted && !Recorder.pending()) {
                wanted = false;
                if (Player.start(server)) LOG.info("hcl-replay empieza");
                else LOG.info("hcl-replay error: no hay ninguna muerte grabada");
            }
            Player.tickCurrent();
            Theater.tick(server);
        }
        catch (Exception | LinkageError e) {
            // Sin repetición se puede jugar; lo que no puede pasar es que tire el servidor.
            Recorder.on = false;
            wanted = false;
            Player.stop();
            LOG.error("hcl-replay error", e);
        }
    }
}
