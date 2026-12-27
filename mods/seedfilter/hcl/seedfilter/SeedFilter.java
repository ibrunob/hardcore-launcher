package hcl.seedfilter;

import java.util.Set;
import java.util.concurrent.ThreadLocalRandom;
import net.minecraft.SharedConstants;
import net.minecraft.core.Holder;
import net.minecraft.core.HolderLookup;
import net.minecraft.core.registries.Registries;
import net.minecraft.data.registries.VanillaRegistries;
import net.minecraft.server.Bootstrap;
import net.minecraft.world.level.biome.Biome;
import net.minecraft.world.level.biome.Climate;
import net.minecraft.world.level.biome.MultiNoiseBiomeSource;
import net.minecraft.world.level.biome.MultiNoiseBiomeSourceParameterList;
import net.minecraft.world.level.biome.MultiNoiseBiomeSourceParameterLists;
import net.minecraft.world.level.levelgen.NoiseGeneratorSettings;
import net.minecraft.world.level.levelgen.RandomState;
import net.minecraft.world.level.levelgen.densityfunction.SamplerContext;
import net.minecraft.world.level.levelgen.synth.NormalNoise;

/**
 * Busca una semilla al estilo MCSR (Filtered Seed Glitchless) comprobando biomas reales de Minecraft sin crear chunks:
 * - Aldea cerca del spawn (0, 0) en bioma válido y spawn en tierra.
 * - Portal en ruinas cerca de la aldea.
 * - Bastión (no basalt_deltas) y fortaleza cerca de la entrada equivalente en el Nether, y próximos entre sí.
 */
public final class SeedFilter {
    private static final Set<String> VILLAGE_BIOMES = Set.of(
        "minecraft:plains", "minecraft:meadow", "minecraft:desert",
        "minecraft:savanna", "minecraft:snowy_plains", "minecraft:taiga"
    );
    private static final Set<String> BASTION_BIOMES = Set.of(
        "minecraft:crimson_forest", "minecraft:nether_wastes",
        "minecraft:soul_sand_valley", "minecraft:warped_forest"
    );

    // Constantes exactas de LegacyRandomSource y data/minecraft/worldgen/structure_set/*.json.
    private static final long MULT = 0x5DEECE66DL, ADD = 0xBL, MASK = (1L << 48) - 1;
    private static final long REGION_X = 341873128712L, REGION_Z = 132897987541L;
    private static final int VILLAGE_SPACING = 34, VILLAGE_SEP = 8, VILLAGE_SALT = 10387312;
    private static final int PORTAL_SPACING = 40, PORTAL_SEP = 15, PORTAL_SALT = 34222645;
    private static final int NETHER_SPACING = 27, NETHER_SEP = 4, NETHER_SALT = 30084232;

    private static final int MAX_VILLAGE = 144, MAX_PORTAL = 224, MAX_BASTION = 144, MAX_FORT = 160, MAX_BF_DIST = 200;
    private static final long MAX_TRIES = 20_000_000L;

    private SeedFilter() { }

    public static void main(String[] args) {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        HolderLookup.Provider lookup = VanillaRegistries.createWorldLookup();
        HolderLookup.RegistryLookup<NormalNoise> noises = lookup.lookupOrThrow(Registries.NOISE);
        HolderLookup.RegistryLookup<NoiseGeneratorSettings> settings = lookup.lookupOrThrow(Registries.NOISE_SETTINGS);
        HolderLookup.RegistryLookup<MultiNoiseBiomeSourceParameterList> presets = lookup.lookupOrThrow(Registries.MULTI_NOISE_BIOME_SOURCE_PARAMETER_LIST);

        NoiseGeneratorSettings owSet = settings.getOrThrow(NoiseGeneratorSettings.OVERWORLD).value();
        NoiseGeneratorSettings neSet = settings.getOrThrow(NoiseGeneratorSettings.NETHER).value();
        MultiNoiseBiomeSource owSrc = MultiNoiseBiomeSource.createFromList(presets.getOrThrow(MultiNoiseBiomeSourceParameterLists.OVERWORLD).value().parameters());
        MultiNoiseBiomeSource neSrc = MultiNoiseBiomeSource.createFromList(presets.getOrThrow(MultiNoiseBiomeSourceParameterLists.NETHER).value().parameters());

        ThreadLocalRandom rng = ThreadLocalRandom.current();
        for (long tried = 0; tried < MAX_TRIES; tried++) {
            long seed = rng.nextLong();
            if (seed == 0L) continue;

            // 1. Aldea más cercana a (0, 0).
            int[] v = closest(seed, 0, 0, -1, 0, VILLAGE_SPACING, VILLAGE_SEP, VILLAGE_SALT);
            int vx = v[0] * 16 + 8, vz = v[1] * 16 + 8;
            int vd2 = vx * vx + vz * vz;
            if (vd2 > MAX_VILLAGE * MAX_VILLAGE) continue;

            // 2. Portal en ruinas cercano a (0, 0) y a la aldea.
            int[] rp = closest(seed, 0, 0, -1, 0, PORTAL_SPACING, PORTAL_SEP, PORTAL_SALT);
            int rpx = rp[0] * 16 + 8, rpz = rp[1] * 16 + 8;
            int rpd2 = rpx * rpx + rpz * rpz;
            if (rpd2 > MAX_PORTAL * MAX_PORTAL) continue;
            if (sq(rpx - vx, rpz - vz) > MAX_PORTAL * MAX_PORTAL) continue;

            // 3. Bastión y fortaleza cerca de las coordenadas del Nether equivalentes a la aldea.
            int nx = vx >> 3, nz = vz >> 3;
            int rx0 = Math.floorDiv(nx >> 4, NETHER_SPACING), rz0 = Math.floorDiv(nz >> 4, NETHER_SPACING);
            int bx = 0, bz = 0, bd2 = Integer.MAX_VALUE;
            int fx = 0, fz = 0, fd2 = Integer.MAX_VALUE;
            for (int rx = rx0 - 1; rx <= rx0 + 1; rx++) {
                for (int rz = rz0 - 1; rz <= rz0 + 1; rz++) {
                    int[] c = structureChunk(seed, rx, rz, NETHER_SPACING, NETHER_SEP, NETHER_SALT);
                    int x = c[0] * 16 + 8, z = c[1] * 16 + 8;
                    int d2 = sq(x - nx, z - nz);
                    if (isBastion(seed, c[0], c[1])) {
                        if (d2 < bd2) { bd2 = d2; bx = x; bz = z; }
                    } else {
                        if (d2 < fd2) { fd2 = d2; fx = x; fz = z; }
                    }
                }
            }
            if (bd2 > MAX_BASTION * MAX_BASTION || fd2 > MAX_FORT * MAX_FORT) continue;
            if (sq(bx - fx, bz - fz) > MAX_BF_DIST * MAX_BF_DIST) continue;

            // 4. Verificación real de biomas (sin crear chunks).
            Climate.Sampler owSmp = RandomState.createForTesting(noises, seed, owSet).createClimateSampler(SamplerContext.EMPTY_UNCACHED);
            String spawnBiome = biome(owSrc, owSmp, 0, 64, 0);
            if (spawnBiome.contains("ocean") || spawnBiome.contains("river")) continue;
            String villageBiome = biome(owSrc, owSmp, vx, 64, vz);
            if (!VILLAGE_BIOMES.contains(villageBiome)) villageBiome = biome(owSrc, owSmp, vx, 80, vz);
            if (!VILLAGE_BIOMES.contains(villageBiome)) villageBiome = biome(owSrc, owSmp, vx, 96, vz);
            if (!VILLAGE_BIOMES.contains(villageBiome)) continue;

            Climate.Sampler neSmp = RandomState.createForTesting(noises, seed, neSet).createClimateSampler(SamplerContext.EMPTY_UNCACHED);
            String bastionBiome = biome(neSrc, neSmp, bx, 33, bz);
            if (!BASTION_BIOMES.contains(bastionBiome)) continue;

            System.out.printf("OK %d %s %d %d %d %d %d %d %s %d %d %d %d %d %d%n",
                seed, villageBiome, vx, vz, (int) Math.round(Math.sqrt(vd2)),
                rpx, rpz, (int) Math.round(Math.sqrt(rpd2)),
                bastionBiome, bx, bz, (int) Math.round(Math.sqrt(bd2)),
                fx, fz, (int) Math.round(Math.sqrt(fd2)));
            System.out.flush();
            return;
        }
        System.out.println("FAIL");
        System.exit(1);
    }

    private static int sq(int dx, int dz) { return dx * dx + dz * dz; }

    private static int next(long[] s, int bits) {
        s[0] = (s[0] * MULT + ADD) & MASK;
        return (int) (s[0] >>> (48 - bits));
    }

    private static int nextInt(long[] s, int bound) {
        if ((bound & (bound - 1)) == 0) return (int) ((bound * (long) next(s, 31)) >> 31);
        int bits, val;
        do {
            bits = next(s, 31);
            val = bits % bound;
        } while (bits - val + (bound - 1) < 0);
        return val;
    }

    private static long nextLong(long[] s) {
        return ((long) next(s, 32) << 32) + next(s, 32);
    }

    private static int[] structureChunk(long seed, int rx, int rz, int spacing, int separation, int salt) {
        long[] r = {((rx * REGION_X + rz * REGION_Z + seed + salt) ^ MULT) & MASK};
        int range = spacing - separation;
        return new int[]{rx * spacing + nextInt(r, range), rz * spacing + nextInt(r, range)};
    }

    private static int[] closest(long seed, int tx, int tz, int minR, int maxR, int spacing, int separation, int salt) {
        int[] best = null;
        int bestD2 = Integer.MAX_VALUE;
        for (int rx = minR; rx <= maxR; rx++) {
            for (int rz = minR; rz <= maxR; rz++) {
                int[] c = structureChunk(seed, rx, rz, spacing, separation, salt);
                int d2 = sq(c[0] * 16 + 8 - tx, c[1] * 16 + 8 - tz);
                if (d2 < bestD2) { bestD2 = d2; best = c; }
            }
        }
        return best;
    }

    // Estructura nether_complexes: fortress peso 2, bastion_remnant peso 3.
    private static boolean isBastion(long seed, int cx, int cz) {
        long[] r = {(seed ^ MULT) & MASK};
        long a = nextLong(r), b = nextLong(r);
        r[0] = ((((long) cx * a) ^ ((long) cz * b) ^ seed) ^ MULT) & MASK;
        return nextInt(r, 5) >= 2;
    }

    private static String biome(MultiNoiseBiomeSource src, Climate.Sampler smp, int bx, int by, int bz) {
        Holder<Biome> h = src.getNoiseBiome(smp.sample(bx >> 2, by >> 2, bz >> 2));
        return h.unwrapKey().map(k -> k.identifier().toString()).orElse("");
    }
}
