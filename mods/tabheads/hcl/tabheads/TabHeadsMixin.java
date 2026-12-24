package hcl.tabheads;

import com.llamalad7.mixinextras.injector.ModifyExpressionValue;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;

/**
 * El juego solo pinta las cabezas en la lista de jugadores si el servidor dice estar en modo online.
 * Cambia ese dato en el paquete de entrada; la verificación de cuentas del servidor no se toca.
 */
@Mixin(targets = "net.minecraft.server.players.PlayerList")
abstract class TabHeadsMixin {
    // require = 0: si una versión futura cambia esto, el servidor arranca igual, sin cabezas.
    @ModifyExpressionValue(method = "placeNewPlayer", require = 0,
        at = @At(value = "INVOKE", target = "Lnet/minecraft/server/MinecraftServer;usesAuthentication()Z"))
    private boolean hcl$showHeads(boolean online) {
        return true;
    }
}
