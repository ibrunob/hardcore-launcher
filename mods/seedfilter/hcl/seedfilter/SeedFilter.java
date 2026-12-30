package hcl.seedfilter;

import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.ThreadLocalRandom;
import java.util.function.Consumer;
import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.core.RegistryAccess;
import net.minecraft.core.registries.Registries;
import net.minecraft.resources.RegistryDataLoader;
import net.minecraft.resources.ResourceKey;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.RegistryLayer;
import net.minecraft.server.packs.PackType;
import net.minecraft.server.packs.repository.ServerPacksSource;
import net.minecraft.server.packs.resources.MultiPackResourceManager;
import net.minecraft.tags.TagLoader;
import net.minecraft.util.datafix.DataFixers;
import net.minecraft.world.level.ChunkPos;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.LevelHeightAccessor;
import net.minecraft.world.level.biome.MultiNoiseBiomeSource;
import net.minecraft.world.level.biome.MultiNoiseBiomeSourceParameterLists;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.chunk.ChunkGeneratorStructureState;
import net.minecraft.world.level.levelgen.Heightmap;
import net.minecraft.world.level.levelgen.NoiseBasedChunkGenerator;
import net.minecraft.world.level.levelgen.NoiseGeneratorSettings;
import net.minecraft.world.level.levelgen.RandomState;
import net.minecraft.world.level.levelgen.densityfunction.SamplerContext;
import net.minecraft.world.level.levelgen.structure.BuiltinStructureSets;
import net.minecraft.world.level.levelgen.structure.BuiltinStructures;
import net.minecraft.world.level.levelgen.structure.PoolElementStructurePiece;
import net.minecraft.world.level.levelgen.structure.StructureSet;
import net.minecraft.world.level.levelgen.structure.StructureStart;
import net.minecraft.world.level.levelgen.structure.TemplateStructurePiece;
import net.minecraft.world.level.levelgen.structure.pieces.StructurePieceSerializationContext;
import net.minecraft.world.level.levelgen.structure.placement.RandomSpreadStructurePlacement;
import net.minecraft.world.level.levelgen.structure.pools.SinglePoolElement;
import net.minecraft.world.level.levelgen.structure.structures.RuinedPortalPiece.VerticalPlacement;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructurePlaceSettings;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureTemplateManager;
import net.minecraft.world.level.storage.LevelStorageSource;

/** Filtro local. Calcula los inicios y las piezas de estructuras de vanilla sin generar el mundo entero. */
public final class SeedFilter {
    enum Route {
        VILLAGE(BuiltinStructureSets.VILLAGES, 112),
        PORTAL(BuiltinStructureSets.RUINED_PORTALS, 80),
        SHIPWRECK(BuiltinStructureSets.SHIPWRECKS, 64),
        TEMPLE(BuiltinStructureSets.DESERT_PYRAMIDS, 80),
        TREASURE(BuiltinStructureSets.BURIED_TREASURES, 48);

        final ResourceKey<StructureSet> key;
        final int radius;

        Route(ResourceKey<StructureSet> key, int radius) {
            this.key = key;
            this.radius = radius;
        }
    }

    private final RegistryAccess registries;
    private final StructureTemplateManager templates;
    private final NoiseBasedChunkGenerator overworld, nether;
    private final StructureSet complexes, villages;

    private SeedFilter(RegistryAccess registries, StructureTemplateManager templates) {
        this.registries = registries;
        this.templates = templates;
        var settings = registries.lookupOrThrow(Registries.NOISE_SETTINGS);
        var presets = registries.lookupOrThrow(Registries.MULTI_NOISE_BIOME_SOURCE_PARAMETER_LIST);
        overworld = new NoiseBasedChunkGenerator(
            MultiNoiseBiomeSource.createFromPreset(presets.getOrThrow(MultiNoiseBiomeSourceParameterLists.OVERWORLD)),
            settings.getOrThrow(NoiseGeneratorSettings.OVERWORLD));
        nether = new NoiseBasedChunkGenerator(
            MultiNoiseBiomeSource.createFromPreset(presets.getOrThrow(MultiNoiseBiomeSourceParameterLists.NETHER)),
            settings.getOrThrow(NoiseGeneratorSettings.NETHER));
        var sets = registries.lookupOrThrow(Registries.STRUCTURE_SET);
        complexes = sets.getValueOrThrow(BuiltinStructureSets.NETHER_COMPLEXES);
        villages = sets.getValueOrThrow(BuiltinStructureSets.VILLAGES);
    }

    public static void main(String[] args) throws Exception {
        withGenerator(filter -> {
            // Se sortea una sola vez. Así los portales, más fáciles de encontrar, no desplazan a las aldeas.
            var rng = ThreadLocalRandom.current();
            Route[] routes = Route.values();
            Route route = routes[rng.nextInt(routes.length)];
            for (int tried = 0; tried < 20_000_000; tried++) {
                String result = filter.check(route, rng.nextLong());
                if (result != null) {
                    System.out.println(result);
                    return;
                }
            }
            System.out.println("FAIL");
        });
    }

    static void withGenerator(Consumer<SeedFilter> search) throws Exception {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        Path scratch = Files.createTempDirectory("hcl-seed-");
        try (var resources = new MultiPackResourceManager(PackType.SERVER_DATA, List.of(ServerPacksSource.createVanillaPackSource().fullResources()));
             var storage = LevelStorageSource.createDefault(scratch).createAccess("templates")) {
            // A diferencia del registro de pruebas, los datos del servidor incluyen las etiquetas de biomas.
            var layers = RegistryLayer.createRegistryAccess();
            var base = layers.getAccessForLoading(RegistryLayer.WORLD);
            var tags = TagLoader.loadTagsForExistingRegistries(resources, base);
            var world = RegistryDataLoader.load(resources, TagLoader.buildUpdatedLookups(base, tags),
                RegistryDataLoader.WORLD_REGISTRIES, Runnable::run).join();
            tags.forEach(tag -> tag.apply());
            var registries = layers.replaceFrom(RegistryLayer.WORLD, world).compositeAccess();
            var templates = new StructureTemplateManager(resources, storage, DataFixers.getDataFixer(), registries.lookupOrThrow(Registries.BLOCK));
            search.accept(new SeedFilter(registries, templates));
        } finally {
            Files.deleteIfExists(scratch.resolve("templates/session.lock"));
            Files.deleteIfExists(scratch.resolve("templates"));
            Files.deleteIfExists(scratch);
        }
    }

    private record Point(int x, int z) {
        Point(ChunkPos chunk) { this(chunk.getMiddleBlockX(), chunk.getMiddleBlockZ()); }
        Point(BlockPos pos) { this(pos.getX(), pos.getZ()); }
        int distance2(Point other) {
            int dx = x - other.x, dz = z - other.z;
            return dx * dx + dz * dz;
        }
        long distance(Point other) { return Math.round(Math.sqrt(distance2(other))); }
    }

    // Una posición posible por región. El tesoro tiene además una tirada de frecuencia por chunk.
    private static List<ChunkPos> candidates(StructureSet set, long seed, Point center, int radius) {
        var placement = (RandomSpreadStructurePlacement) set.placement();
        int step = placement.spacing();
        var result = new ArrayList<ChunkPos>();
        for (int x = Math.floorDiv((center.x - radius) >> 4, step) * step; x <= (center.x + radius) >> 4; x += step) {
            for (int z = Math.floorDiv((center.z - radius) >> 4, step) * step; z <= (center.z + radius) >> 4; z += step) {
                ChunkPos chunk = placement.getPotentialStructureChunk(seed, x, z);
                if (new Point(chunk).distance2(center) <= radius * radius
                    && placement.applyAdditionalChunkRestrictions(chunk.x(), chunk.z(), seed)) result.add(chunk);
            }
        }
        return result;
    }

    private final class Dimension {
        final NoiseBasedChunkGenerator generator;
        final LevelHeightAccessor height;
        final ChunkGeneratorStructureState state;

        Dimension(NoiseBasedChunkGenerator generator, long seed, RandomState random) {
            this.generator = generator;
            height = LevelHeightAccessor.create(generator.getMinY(), generator.getGenDepth());
            state = generator.createState(registries.lookupOrThrow(Registries.STRUCTURE_SET), random, seed);
        }

        StructureStart generate(StructureSet set, ChunkPos chunk) {
            if (!set.placement().isStructureChunk(state, chunk.x(), chunk.z())) return null;
            return set.tryGenerateStartInChunk(generator, registries, state, chunk, height, templates,
                generator == overworld ? Level.OVERWORLD : Level.NETHER,
                state.randomState().createClimateSampler(SamplerContext.EMPTY_UNCACHED));
        }
    }

    private boolean hasWeaponsmith(StructureStart village) {
        for (var piece : village.getPieces()) {
            if (!(piece instanceof PoolElementStructurePiece pool) || !(pool.getElement() instanceof SinglePoolElement house)) continue;
            var id = house.getTemplateLocation();
            if (!id.getPath().contains("/houses/") || id.getPath().contains("/zombie/")) continue;
            var template = templates.getOrEmpty(id);
            for (var chest : template.filterBlocks(BlockPos.ZERO, new StructurePlaceSettings(), Blocks.CHEST)) {
                if (chest.nbt() != null && chest.nbt().getStringOr("LootTable", "").equals("minecraft:chests/village/village_weaponsmith")) return true;
            }
        }
        return false;
    }

    private boolean suitable(Route route, StructureStart start) {
        if (start == null) return false;
        var first = start.getPieces().getFirst();
        return switch (route) {
            case VILLAGE -> hasWeaponsmith(start);
            case PORTAL -> first.createTag(new StructurePieceSerializationContext(registries, templates))
                .read("VerticalPlacement", VerticalPlacement.CODEC).orElse(null) == VerticalPlacement.ON_LAND_SURFACE;
            case SHIPWRECK -> first instanceof TemplateStructurePiece ship
                && ship.template().filterBlocks(BlockPos.ZERO, new StructurePlaceSettings(), Blocks.CHEST).size() >= 3;
            case TEMPLE, TREASURE -> true;
        };
    }

    private RandomState randomState(NoiseBasedChunkGenerator generator, long seed) {
        return RandomState.createForGenerator(registries.lookupOrThrow(Registries.NOISE), seed, generator,
            LevelHeightAccessor.create(generator.getMinY(), generator.getGenDepth()));
    }

    // Muestra barata antes de calcular el spawn. La decisión final la toma tryGenerateStartInChunk.
    private boolean possibleBiome(StructureSet target, ChunkPos chunk, RandomState random) {
        var sampler = random.createClimateSampler(SamplerContext.EMPTY_UNCACHED);
        var source = (MultiNoiseBiomeSource) overworld.getBiomeSource();
        var biome = source.getNoiseBiome(sampler.sample(chunk.getMiddleBlockX() >> 2, 16, chunk.getMiddleBlockZ() >> 2));
        return target.structures().stream().anyMatch(entry -> entry.structure().value().biomes().contains(biome));
    }

    String check(Route route, long seed) {
        if (seed == 0) return null;
        // Prefiltro barato alrededor del origen. Después se comprueban las distancias desde la salida elegida.
        var origin = new Point(0, 0);
        var nearby = candidates(complexes, seed, origin, 160);
        if (nearby.size() < 2) return null;
        if (nearby.size() == 2 && new Point(nearby.getFirst()).distance2(new Point(nearby.getLast())) > 200 * 200) return null;
        var target = registries.lookupOrThrow(Registries.STRUCTURE_SET).getValueOrThrow(route.key);
        var options = candidates(target, seed, origin, route.radius);
        if (options.isEmpty()) return null;

        var random = randomState(overworld, seed);
        options.removeIf(chunk -> !possibleBiome(target, chunk, random));
        if (options.isEmpty()) return null;
        var ow = new Dimension(overworld, seed, random);
        var spawn = new Point(ow.state.getDimensionOrigin());
        options.removeIf(chunk -> new Point(chunk).distance2(spawn) > route.radius * route.radius);
        if (options.isEmpty()) return null;
        if (route != Route.VILLAGE && !candidates(villages, seed, spawn, 144).isEmpty()) return null;
        if (overworld.getFirstFreeHeight(spawn.x, spawn.z, Heightmap.Types.OCEAN_FLOOR_WG, ow.height, random) < overworld.getSeaLevel()) return null;

        for (var option : options) {
            if (!suitable(route, ow.generate(target, option))) continue;
            var place = new Point(option);
            var entry = new Point(place.x >> 3, place.z >> 3);
            var distances = checkNether(seed, nearby, entry);
            if (distances != null) return "OK " + seed + " " + route + " " + place.distance(spawn) + " " + distances;
        }
        return null;
    }

    private String checkNether(long seed, List<ChunkPos> nearby, Point entry) {
        var ne = new Dimension(nether, seed, randomState(nether, seed));
        var structures = registries.lookupOrThrow(Registries.STRUCTURE);
        Point bastion = null, fortress = null;
        for (var chunk : nearby) {
            var pos = new Point(chunk);
            if (pos.distance2(entry) > 160 * 160) continue;
            var start = ne.generate(complexes, chunk);
            if (start == null) continue;
            if (start.getStructure() == structures.getValueOrThrow(BuiltinStructures.BASTION_REMNANT)
                && pos.distance2(entry) <= 144 * 144) bastion = pos;
            if (start.getStructure() == structures.getValueOrThrow(BuiltinStructures.FORTRESS)) fortress = pos;
            if (bastion != null && fortress != null && bastion.distance2(fortress) <= 200 * 200)
                return bastion.distance(entry) + " " + fortress.distance(entry);
        }
        return null;
    }
}
