package hcl.fullbright.mixin;

import hcl.fullbright.Fullbright;
import net.minecraft.client.Minecraft;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

/** Comprueba la tecla de Fullbright cuando el jugador está en la partida sin ninguna pantalla abierta. */
@Mixin(Minecraft.class)
abstract class KeysMixin {
    @Inject(method = "handleKeybinds", at = @At("HEAD"))
    private void hcl$fullbrightToggle(CallbackInfo ci) {
        Fullbright.checkKey((Minecraft) (Object) this);
    }
}
