package hcl.replay.mixin;

import hcl.replay.Theater;
import net.minecraft.world.entity.LivingEntity;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

/** Los monstruos no van a por quien está viendo una repetición. */
@Mixin(LivingEntity.class)
abstract class SafeMixin {
    @Inject(method = "canBeSeenAsEnemy", at = @At("HEAD"), cancellable = true)
    private void hcl$ignore(CallbackInfoReturnable<Boolean> cir) {
        if (Theater.safe((LivingEntity) (Object) this)) cir.setReturnValue(false);
    }
}
