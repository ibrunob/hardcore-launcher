package hcl.fullbright;

import com.mojang.blaze3d.platform.InputConstants;
import java.util.Arrays;
import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.renderer.LightmapRenderStateExtractor;
import net.minecraft.client.renderer.state.LightmapRenderState;
import net.minecraft.network.chat.Component;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * Iluminación máxima en cuevas, de noche y en el Nether/End, con tecla G (configurable en Controles) para activarla o apagarla.
 * Se modifica la luz ambiente del mapa de luz en lugar de subir la gamma, así no hay artefactos ni tintes en negro puro.
 */
public final class Fullbright {
    private static final Logger LOG = LoggerFactory.getLogger("hcl-fullbright");
    private static boolean enabled = true;
    private static boolean broken;
    private static KeyMapping key;

    private Fullbright() { }

    /** Añade la tecla de alternar a las de Minecraft antes de cargar options.txt, para que se pueda reasignar y guardar. */
    public static KeyMapping[] withKey(KeyMapping[] mappings) {
        if (broken) return mappings;
        try {
            // Por nombre y no por InputConstants.KEY_G: en la 26.1 vale 71 (GLFW) y en la 26.4 vale 10 (SDL).
            if (key == null) key = new KeyMapping("Fullbright", InputConstants.getKey("key.keyboard.g").getValue(), KeyMapping.Category.MISC);
            KeyMapping[] out = Arrays.copyOf(mappings, mappings.length + 1);
            out[mappings.length] = key;
            return out;
        } catch (RuntimeException | LinkageError e) {
            broken = true;
            LOG.error("hcl-fullbright error", e);
            return mappings;
        }
    }

    /** Se llama desde handleKeybinds, así que no salta al escribir en el chat ni en inventarios. */
    public static void checkKey(Minecraft mc) {
        if (broken || key == null) return;
        try {
            boolean changed = false;
            while (key.consumeClick()) {
                enabled = !enabled;
                changed = true;
            }
            if (changed && mc.player != null) {
                mc.player.sendOverlayMessage(Component.literal(enabled ? "Fullbright: activado" : "Fullbright: desactivado"));
            }
        } catch (RuntimeException | LinkageError e) {
            broken = true;
            LOG.error("hcl-fullbright error", e);
        }
    }

    /** Un fallo aquí no puede tirar el juego: se queda con la luz normal. */
    public static void apply(LightmapRenderState state) {
        if (broken || !enabled || !state.needsUpdate) return;
        try {
            state.ambientColor = LightmapRenderStateExtractor.WHITE;
        } catch (RuntimeException | LinkageError e) {
            broken = true;
            LOG.error("hcl-fullbright error", e);
        }
    }
}
