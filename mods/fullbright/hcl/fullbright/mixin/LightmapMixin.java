package hcl.fullbright.mixin;

import hcl.fullbright.Fullbright;
import net.minecraft.client.renderer.LightmapRenderStateExtractor;
import net.minecraft.client.renderer.state.LightmapRenderState;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

/** Deja la luz ambiente al máximo justo después de calcular el estado del mapa de luz. */
@Mixin(LightmapRenderStateExtractor.class)
abstract class LightmapMixin {
    @Inject(method = "extract", at = @At("RETURN"))
    private void hcl$fullbright(LightmapRenderState state, float partialTick, CallbackInfo ci) {
        Fullbright.apply(state);
    }
}
