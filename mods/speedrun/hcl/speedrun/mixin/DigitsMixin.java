package hcl.speedrun.mixin;

import hcl.speedrun.Digits;
import java.util.Optional;
import net.minecraft.resources.Identifier;
import net.minecraft.server.packs.resources.MultiPackResourceManager;
import net.minecraft.server.packs.resources.Resource;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

/** Sirve las cifras como si fueran una textura más del juego, que es lo único que no cambia de una versión a otra. */
@Mixin(MultiPackResourceManager.class)
abstract class DigitsMixin {
    @Inject(method = "getResource", at = @At("HEAD"), cancellable = true)
    private void hcl$digits(Identifier id, CallbackInfoReturnable<Optional<Resource>> result) {
        if (!Digits.NAMESPACE.equals(id.getNamespace())) return;
        result.setReturnValue(((MultiPackResourceManager) (Object) this).listPacks().findFirst().map(pack -> new Resource(pack, () -> Digits.open(id.getPath()))));
    }
}
