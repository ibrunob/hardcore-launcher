package hcl.speedrun;

import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.resources.Identifier;
import net.minecraft.world.scores.Objective;
import net.minecraft.world.scores.ReadOnlyScoreInfo;
import net.minecraft.world.scores.ScoreHolder;
import net.minecraft.world.scores.Scoreboard;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * El cronómetro del intento, arriba a la izquierda. El launcher de quien aloja apunta el tiempo en un marcador que el juego
 * normal recibe pero no enseña; en un servidor sin él aquí no sale nada.
 */
public final class Overlay {
    private static final Logger LOG = LoggerFactory.getLogger("hcl-crono");
    /** Uno por cada objetivo de Runs.Steps, en corto. */
    private static final String[] STEPS = {"Hierro", "Nether", "Fortaleza", "Blaze", "Portal del End", "End", "Dragón"};
    private static final double SPLIT_MS = 8000;
    /** Medidas en píxeles de la interfaz: cifras grandes, centésimas, margen y alto de la caja y de la línea de abajo. */
    private static final int BIG = 14, SMALL = 9, PAD = 3, HIGH = 19, LINE = 11;
    private static final int BLACK = 0xFF000000, WHITE = 0xFFFFFFFF, GREEN = 0xFF5BDB73;

    private static boolean broken;
    private static Scoreboard board; // hay uno por cada entrada a un servidor
    private static Pace pace;
    private static int step, reached;
    private static double splitAt;

    private Overlay() { }

    /** Un fallo de aquí no puede tirar el juego: se queda sin cronómetro y ya está. */
    public static void draw(GuiGraphicsExtractor graphics) {
        if (broken) return;
        try { show(graphics); }
        catch (RuntimeException | LinkageError e) { broken = true; LOG.error("hcl-crono error", e); }
    }

    private static void show(GuiGraphicsExtractor graphics) {
        Minecraft mc = Minecraft.getInstance();
        if (mc.level == null) return;
        Scoreboard now = mc.level.getScoreboard();
        Objective scores = now.getObjective("hcl");
        int state = score(now, scores, "#estado"), done = Math.min(score(now, scores, "#hito"), STEPS.length), value = score(now, scores, "#tiempo");
        if (state < 0 || done < 0 || value < 0) return;
        double ms = System.nanoTime() / 1e6;
        // Lo que ya estaba hecho al entrar no se anuncia.
        if (now != board) { board = now; pace = new Pace(); step = done; splitAt = -SPLIT_MS; }
        if (done > step) { splitAt = ms; reached = Math.max(0, score(now, scores, "#cuando")); }
        step = done;
        pace.hear(value, state, ms);
        long time = pace.at(ms);
        if (mc.debugEntries.isOverlayVisible()) return; // F3 usa la misma esquina

        int width = clock(graphics, mc.getWindow().getGuiScale(), time, state);
        if (ms - splitAt >= SPLIT_MS || step < 1) return;
        String name = STEPS[step - 1] + " ", at = text(reached);
        int w = mc.font.width(name);
        graphics.fill(0, HIGH, Math.max(width, PAD * 2 + w + mc.font.width(at)), HIGH + LINE, BLACK);
        graphics.text(mc.font, name, PAD, HIGH + 1, WHITE, false);
        graphics.text(mc.font, at, PAD + w, HIGH + 1, GREEN, false);
    }

    /** Devuelve lo que ocupa a lo ancho. */
    private static int clock(GuiGraphicsExtractor graphics, int scale, long time, int state) {
        String big = text(time), small = "." + two(time / 10 % 100);
        // Con la caja del ancho justo para una hora no cambia de tamaño al llegar a ella.
        int h = BIG * scale, need = Math.max(width("0:00:00", h) + width(".00", SMALL * scale), width(big, h) + width(small, SMALL * scale)) + PAD * 2 * scale;
        // En pantallas muy pequeñas no llega hasta la barra del dragón: primero pierde el hueco de la izquierda y luego encoge.
        int room = (graphics.guiWidth() / 2 - 93) * scale, tight = width(big, h) + width(small, SMALL * scale) + PAD * 2 * scale;
        double fit = Math.min(1, (double) room / tight);
        int s = Math.max(5, (int) (SMALL * scale * fit)), wide = Math.min(need, Math.max(room, 1));
        h = Math.max(8, (int) (h * fit));
        int color = state == Pace.DONE ? 1 : state == Pace.PAUSED ? 2 : 0, gui = -Math.floorDiv(-wide, scale), base = (HIGH - PAD) * scale;
        graphics.fill(0, 0, gui, HIGH, BLACK);
        graphics.pose().pushMatrix();
        graphics.pose().scale(1f / scale, 1f / scale);
        int x = gui * scale - PAD * scale - width(big, h) - width(small, s);
        x = put(graphics, big, x, base, h, color);
        put(graphics, small, x, base, s, color);
        graphics.pose().popMatrix();
        return gui;
    }

    private static int put(GuiGraphicsExtractor graphics, String text, int x, int base, int height, int color) {
        Identifier image = Identifier.fromNamespaceAndPath(Digits.NAMESPACE, Digits.path(height, color));
        float all = Digits.total(height);
        for (char c : text.toCharArray()) {
            int w = Digits.width(c, height), from = Digits.left(c, height);
            graphics.blit(image, x, base - height, x + w, base, from / all, (from + w) / all, 0, 1);
            x += w;
        }
        return x;
    }

    private static int width(String text, int height) { return text.chars().map(c -> Digits.width((char) c, height)).sum(); }

    /** -1 si no está. */
    private static int score(Scoreboard board, Objective scores, String name) {
        ReadOnlyScoreInfo s = scores == null ? null : board.getPlayerScoreInfo(ScoreHolder.forNameOnly(name), scores);
        return s == null ? -1 : s.value();
    }

    private static String two(long n) { return n < 10 ? "0" + n : "" + n; }
    /** «3:20», o «1:03:20» desde la hora. */
    private static String text(long ms) {
        long s = ms / 1000;
        return s < 3600 ? s / 60 + ":" + two(s % 60) : s / 3600 + ":" + two(s / 60 % 60) + ":" + two(s % 60);
    }
}
