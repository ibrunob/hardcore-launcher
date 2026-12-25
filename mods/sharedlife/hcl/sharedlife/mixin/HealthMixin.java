package hcl.sharedlife.mixin;

import com.llamalad7.mixinextras.injector.wrapmethod.WrapMethod;
import com.llamalad7.mixinextras.injector.wrapoperation.Operation;
import hcl.sharedlife.SharedLife;
import net.minecraft.world.entity.LivingEntity;
import org.spongepowered.asm.mixin.Mixin;

/** Por aquí pasan todos los golpes y todas las curas. */
@Mixin(LivingEntity.class)
abstract class HealthMixin {
    @WrapMethod(method = "setHealth")
    private void hcl$share(float health, Operation<Void> set) {
        set.call(SharedLife.change((LivingEntity) (Object) this, health));
    }
}
