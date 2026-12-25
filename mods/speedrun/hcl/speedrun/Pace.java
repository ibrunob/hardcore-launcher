package hcl.speedrun;

/**
 * El tiempo lo cuenta el servidor y llega cada segundo, con más o menos retraso. Entre aviso y aviso corre el reloj de aquí,
 * que se acerca poco a poco al del servidor: ni salta, ni va hacia atrás. Todo en milésimas.
 */
final class Pace {
    static final int PAUSED = 0, RUNNING = 1, DONE = 2;
    /** Con más diferencia que esto ya no es retraso, es otro tiempo: se pone sin más. */
    private static final double FAR = 1500;
    /** Si pasa esto sin noticias, el servidor está atascado o se ha caído. */
    private static final double LOST = 5000;

    private int value, state = -1;
    private double heard, ahead, shown, last;

    /** Lo último que se sabe del servidor. Se puede repetir en cada fotograma. */
    void hear(int value, int state, double now) {
        if (value == this.value && state == this.state) return;
        double gap = value - now;
        // El aviso que menos ha tardado es el que más se acerca a la verdad; los demás solo lo corrigen un poco.
        if (this.state != RUNNING || gap > ahead || ahead - gap > FAR) ahead = gap;
        else ahead += (gap - ahead) * .1;
        this.value = value;
        this.state = state;
        heard = now;
    }

    long at(double now) {
        double passed = Math.max(0, now - last);
        last = now;
        if (state == DONE) shown = value;
        else if (state != RUNNING) { if (shown < value || shown - value > FAR) shown = value; }
        else if (now - heard < LOST) {
            double off = ahead + now - shown - passed;
            shown = Math.abs(off) > FAR ? ahead + now : shown + passed + off * Math.min(1, passed / FAR);
        }
        return (long) shown;
    }
}
