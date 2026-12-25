package hcl.speedrun.mixin;

import com.llamalad7.mixinextras.sugar.Local;
import hcl.speedrun.Overlay;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Pseudo;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

/**
 * Justo antes del marcador lateral: con F1 no se llega aquí, y los títulos, el chat y el Tab quedan por encima.
 * En la 26.1 todo esto estaba en Gui; después pasó a Hud.
 */
@Pseudo
@Mixin(targets = {"net.minecraft.client.gui.Gui", "net.minecraft.client.gui.Hud"})
abstract class HudMixin {
    @Inject(method = "extractScoreboardSidebar", at = @At("HEAD"))
    private void hcl$timer(CallbackInfo ci, @Local(argsOnly = true) GuiGraphicsExtractor graphics) {
        Overlay.draw(graphics);
    }
}
