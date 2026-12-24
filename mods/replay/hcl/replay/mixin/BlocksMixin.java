package hcl.replay.mixin;

import hcl.replay.Recorder;
import net.minecraft.core.BlockPos;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.world.level.block.state.BlockState;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

/** Apunta los bloques que cambian, para poder ponerlos como estaban. */
@Mixin(ServerLevel.class)
abstract class BlocksMixin {
    @Inject(method = "sendBlockUpdated", at = @At("HEAD"))
    private void hcl$record(BlockPos pos, BlockState before, BlockState after, int flags, CallbackInfo ci) {
        Recorder.block((ServerLevel) (Object) this, pos, before, after);
    }
}
