package hcl.replay.mixin;

import hcl.replay.Theater;
import net.minecraft.network.protocol.Packet;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.server.network.ServerGamePacketListenerImpl;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Shadow;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

/** Quien está viendo una repetición no mueve a su personaje. */
@Mixin(ServerGamePacketListenerImpl.class)
abstract class ListenMixin {
    @Shadow public ServerPlayer player;

    @Inject(method = "shouldHandleMessage", at = @At("HEAD"), cancellable = true)
    private void hcl$ignore(Packet<?> packet, CallbackInfoReturnable<Boolean> cir) {
        if (Theater.dropIn(player, packet)) cir.setReturnValue(false);
    }
}
