package hcl.sharedlife.mixin;

import com.llamalad7.mixinextras.injector.wrapmethod.WrapMethod;
import com.llamalad7.mixinextras.injector.wrapoperation.Operation;
import hcl.sharedlife.SharedLife;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.food.FoodData;
import org.spongepowered.asm.mixin.Mixin;

/** Distingue la vida que se recupera por estar bien comido, que se reparte: lo que cura y lo que gasta. */
@Mixin(FoodData.class)
abstract class FoodMixin {
    @WrapMethod(method = "tick")
    private void hcl$eat(ServerPlayer player, Operation<Void> tick) {
        SharedLife.eating(player);
        try { tick.call(player); }
        finally { SharedLife.eating(null); }
    }

    @WrapMethod(method = "addExhaustion")
    private void hcl$spend(float amount, Operation<Void> add) {
        add.call(amount / SharedLife.eaters());
    }
}
