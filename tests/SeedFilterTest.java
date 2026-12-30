package hcl.seedfilter;

import hcl.seedfilter.SeedFilter.Route;

/** Pruebas opcionales con el generador de Minecraft 26.4.1. */
public final class SeedFilterTest {
    public static void main(String[] args) throws Exception {
        SeedFilter.withGenerator(filter -> {
            expect(filter, Route.VILLAGE, 3742046933514607735L, "51 94 158");
            expect(filter, Route.PORTAL, 452338173015808974L, "36 133 112");
            expect(filter, Route.SHIPWRECK, -6065805602778247812L, "58 77 81");
            expect(filter, Route.TEMPLE, -7869407673073527958L, "58 123 145");
            expect(filter, Route.TREASURE, 6140036931178971552L, "36 113 107");

            // Aldea en el chunk (1, 1) y Nether válido, pero sin cofre de herrero.
            if (filter.check(Route.VILLAGE, -8377659157467273749L) != null)
                throw new AssertionError("Ha aceptado una aldea sin herrero");
        });
        System.out.println("Filtro de semillas: 6 pruebas correctas");
    }

    private static void expect(SeedFilter filter, Route route, long seed, String distances) {
        String actual = filter.check(route, seed);
        if (!("OK " + seed + " " + route + " " + distances).equals(actual))
            throw new AssertionError(route + " con semilla " + seed + ": " + actual);
    }
}
