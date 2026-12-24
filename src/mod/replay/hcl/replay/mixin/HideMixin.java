package hcl.replay.mixin;

import hcl.replay.Player;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.entity.Entity;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

/** Durante la repetición solo se ven los actores, no las criaturas de verdad. */
@Mixin(Entity.class)
abstract class HideMixin {
    @Inject(method = "broadcastToPlayer", at = @At("HEAD"), cancellable = true)
    private void hcl$hide(ServerPlayer viewer, CallbackInfoReturnable<Boolean> cir) {
        if (Player.active()) cir.setReturnValue(false);
    }
}
