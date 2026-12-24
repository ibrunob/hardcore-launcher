package hcl.replay.mixin;

import hcl.replay.Recorder;
import hcl.replay.Theater;
import io.netty.channel.ChannelFutureListener;
import net.minecraft.network.protocol.Packet;
import net.minecraft.server.network.ServerCommonPacketListenerImpl;
import net.minecraft.server.network.ServerGamePacketListenerImpl;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

/** Apunta los sonidos, partículas y explosiones que percibe cada jugador, y no le manda los del mundo si está viendo una repetición. */
@Mixin(ServerCommonPacketListenerImpl.class)
abstract class PacketsMixin {
    @Inject(method = "send(Lnet/minecraft/network/protocol/Packet;Lio/netty/channel/ChannelFutureListener;)V", at = @At("HEAD"), cancellable = true)
    private void hcl$record(Packet<?> packet, ChannelFutureListener listener, CallbackInfo ci) {
        if (!((Object) this instanceof ServerGamePacketListenerImpl game)) return;
        if (!Theater.ours()) Recorder.packet(game.player, packet);
        if (Theater.dropOut(game.player, packet)) ci.cancel();
    }
}
