package hcl.speedrun;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.zip.CRC32;
import java.util.zip.DeflaterOutputStream;

/**
 * Las cifras del cronómetro, dibujadas aquí a base de barras y arcos. Se hacen del tamaño exacto en el que se van a ver,
 * que así salen nítidas con cualquier escala de la interfaz.
 */
public final class Digits {
    public static final String NAMESPACE = "hcl-speedrun";
    static final String ALL = "0123456789:.";
    /** Color de arriba y de abajo: en marcha, terminado y en pausa. */
    static final int[][] COLORS = {{0xBDF2C4, 0x35C653}, {0xC4E6FF, 0x2396F2}, {0xD9D9D9, 0x8A8A8A}};

    /** Ancho de una cifra y de un punto, y grosor del trazo, con la altura como unidad. */
    private static final double DIGIT = .7, DOT = .33, PEN = .165;
    private static final int SAMPLES = 5;

    private Digits() { }

    static int width(char c, int height) { return (int) Math.round((c < '0' || c > '9' ? DOT : DIGIT) * height); }
    /** Dónde empieza cada una dentro de la imagen, separadas para que no se toquen. */
    static int left(char c, int height) {
        int x = 0;
        for (char o : ALL.substring(0, ALL.indexOf(c)).toCharArray()) x += width(o, height) + 1;
        return x;
    }
    static int total(int height) { return left('.', height) + width('.', height); }

    static String path(int height, int color) { return height + "/" + color + ".png"; }

    public static InputStream open(String path) throws IOException {
        String[] p = path.replace(".png", "").split("/");
        return new ByteArrayInputStream(png(Integer.parseInt(p[0]), COLORS[Integer.parseInt(p[1])]));
    }

    private static byte[] png(int height, int[] color) throws IOException {
        int width = total(height);
        byte[] rows = new byte[height * (1 + width * 4)];
        for (char c : ALL.toCharArray()) {
            int x0 = left(c, height), w = width(c, height);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < w; x++) {
                    int in = 0;
                    for (int i = 0; i < SAMPLES * SAMPLES; i++)
                        if (inside(c, (x + (i % SAMPLES + .5) / SAMPLES - (w - (c < '0' || c > '9' ? DOT : DIGIT) * height) / 2) / height, (y + (i / SAMPLES + .5) / SAMPLES) / height)) in++;
                    double down = (y + .5) / height;
                    int at = y * (1 + width * 4) + 1 + (x0 + x) * 4;
                    for (int k = 0; k < 3; k++) rows[at + k] = (byte) Math.round((color[0] >> 16 - k * 8 & 255) * (1 - down) + (color[1] >> 16 - k * 8 & 255) * down);
                    rows[at + 3] = (byte) (in * 255 / (SAMPLES * SAMPLES));
                }
        }
        ByteArrayOutputStream packed = new ByteArrayOutputStream(), out = new ByteArrayOutputStream();
        try (DeflaterOutputStream z = new DeflaterOutputStream(packed)) { z.write(rows); }
        out.write(new byte[] {(byte) 0x89, 'P', 'N', 'G', 13, 10, 26, 10});
        chunk(out, "IHDR", ByteBuffer.allocate(13).putInt(width).putInt(height).put((byte) 8).put((byte) 6).array());
        chunk(out, "IDAT", packed.toByteArray());
        chunk(out, "IEND", new byte[0]);
        return out.toByteArray();
    }
    private static void chunk(ByteArrayOutputStream out, String type, byte[] data) throws IOException {
        byte[] body = Arrays.copyOf(type.getBytes(StandardCharsets.US_ASCII), 4 + data.length);
        System.arraycopy(data, 0, body, 4, data.length);
        CRC32 crc = new CRC32();
        crc.update(body);
        out.write(ByteBuffer.allocate(4).putInt(data.length).array());
        out.write(body);
        out.write(ByteBuffer.allocate(4).putInt((int) crc.getValue()).array());
    }

    // ---------- las formas, en una caja de alto 1 y con la y hacia abajo ----------

    private static boolean inside(char c, double x, double y) {
        return switch (c) {
            case '0' -> arc(x, y, .35, .5, .235, .4175, 0, 360);
            case '1' -> box(x, y, .315, 0, .48, 1) || bar(x, y, .4, .045, .2, .2);
            case '2' -> arc(x, y, .35, .3075, .225, .225, 175, 402) || bar(x, y, .517, .458, .15, .9) || box(x, y, .06, 1 - PEN, .64, 1);
            case '3' -> arc(x, y, .335, .2875, .205, .205, 185, 450) || box(x, y, .24, .41, .34, .41 + PEN) || arc(x, y, .335, .7, .235, .2175, 270, 530);
            case '4' -> box(x, y, .41, 0, .57, 1) || box(x, y, .03, .64, .67, .64 + PEN * .95) || y > 0 && bar(x, y, .5, -.02, .1, .7);
            case '5' -> box(x, y, .135, 0, .6, PEN) || bar(x, y, .215, .03, .16, .5) || arc(x, y, .335, .665, .24, .2525, 212, 515);
            case '6' -> arc(x, y, .35, .665, .235, .2525, 0, 360) || y > 0 && y < .6 && bar(x, y, .47, -.03, .15, .56);
            case '7' -> box(x, y, .06, 0, .64, PEN) || y < 1 && bar(x, y, .56, .1, .22, 1.05);
            case '8' -> arc(x, y, .35, .27, .185, .1875, 0, 360) || arc(x, y, .35, .705, .235, .2125, 0, 360);
            case '9' -> inside('6', .7 - x, 1 - y);
            case ':' -> dot(x, y, .38) || dot(x, y, .9);
            default -> dot(x, y, .9);
        };
    }
    private static boolean dot(double x, double y, double cy) { return Math.hypot(x - DOT / 2, y - cy) < .1; }
    private static boolean box(double x, double y, double x0, double y0, double x1, double y1) { return x >= x0 && x < x1 && y >= y0 && y < y1; }
    /** Un trazo recto entre dos puntos. */
    private static boolean bar(double x, double y, double x0, double y0, double x1, double y1) {
        double dx = x1 - x0, dy = y1 - y0, long_ = Math.hypot(dx, dy);
        double along = ((x - x0) * dx + (y - y0) * dy) / long_, aside = ((x - x0) * dy - (y - y0) * dx) / long_;
        return along >= 0 && along <= long_ && Math.abs(aside) < PEN / 2;
    }
    /** Un trazo curvo, en el sentido de las agujas del reloj. El ángulo 0 está a la derecha y el 270, arriba. */
    private static boolean arc(double x, double y, double cx, double cy, double rx, double ry, double from, double to) {
        double dx = x - cx, dy = y - cy, half = PEN / 2;
        if (Math.hypot(dx / (rx + half), dy / (ry + half)) >= 1 || Math.hypot(dx / (rx - half), dy / (ry - half)) < 1) return false;
        double angle = Math.toDegrees(Math.atan2(dy / ry, dx / rx));
        while (angle < from) angle += 360;
        return angle <= to;
    }
}
