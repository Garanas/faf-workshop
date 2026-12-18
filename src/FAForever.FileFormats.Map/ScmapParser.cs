using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace FAForever.FileFormats.Map
{
    /// <summary>
    /// Thrown when the bytes are not a map file this parser understands.
    /// </summary>
    public sealed class ScmapFormatException(string message, long offset)
        : FormatException($"At byte {offset}: {message}")
    {
        /// <summary>
        /// The position in the file where the problem was found.
        /// </summary>
        public long Offset { get; } = offset;
    }

    /// <summary>
    /// Reads the binary map format (<c>.scmap</c>), versions 53, 56 and 60, as the engine reads it
    /// (<c>CWldMap::MapLoad</c>, <c>RWldMapPreviewChunk::Load</c> and <c>CWldTerrainRes::Load</c> in
    /// Draiget/faf-re, commit 2ba55b2, <c>src/sdk/moho/sim/CWldMap.cpp</c>); the library's guide
    /// describes every block.
    /// </summary>
    public static class ScmapParser
    {
        /// <summary>
        /// The first four bytes of a map file: "Map" followed by 0x1a.
        /// </summary>
        public const int Magic = 0x1a70614d;

        /// <summary>
        /// The versions this parser reads.
        /// </summary>
        public static IReadOnlyList<int> SupportedVersions { get; } = [53, 56, 60];

        /// <summary>
        /// Reads a map from a stream, from its current position to the end of the map.
        /// </summary>
        public static Scmap Parse(Stream stream)
        {
            using MemoryStream memory = new MemoryStream();
            stream.CopyTo(memory);
            return Parse(memory.GetBuffer().AsSpan(0, (int)memory.Length));
        }

        /// <summary>
        /// Reads a map. Every byte must belong to the map: trailing bytes are an error.
        /// </summary>
        public static Scmap Parse(ReadOnlySpan<byte> bytes) => Parse(bytes, null);

        /// <summary>
        /// Reads where each part of a map lies in its bytes, as <see cref="Parse(ReadOnlySpan{byte})"/>
        /// reads them: the parts in file order, from the first byte to the last, with the elements of each
        /// list as its children.
        /// </summary>
        /// <exception cref="ScmapFormatException">As for <see cref="Parse(ReadOnlySpan{byte})"/>.</exception>
        public static IReadOnlyList<ScmapSection> ReadSections(ReadOnlySpan<byte> bytes)
        {
            SectionRecorder sections = new SectionRecorder();
            Parse(bytes, sections);
            return sections.Finish<ScmapSection>(bytes.Length, (name, offset, length, detail, children) =>
                new ScmapSection(name, (int)offset, (int)length, detail, children));
        }

        /// <summary>
        /// Reads a map, telling <paramref name="sections"/> where each part lies when it is given. A part is
        /// named after the property of <see cref="Scmap"/> it is read into, so that a path of the model
        /// finds its bytes.
        /// </summary>
        private static Scmap Parse(ReadOnlySpan<byte> bytes, SectionRecorder? sections)
        {
            Reader r = new Reader(bytes) { Fields = sections };

            sections?.Begin("header", r.Position, "the magic number and the major version");
            if (r.Int32() != Magic)
            {
                throw new ScmapFormatException("Not a map file (the magic number is missing)", 0);
            }

            int major = r.Int32();
            if (major != 2)
            {
                throw new ScmapFormatException($"Unknown major version {major}, expected 2", 4);
            }
            sections?.End(r.Position);

            // The preview's header holds 0xbeeffeed, its version (2), the terrain's size as floats (the
            // heightmap repeats it, so it is not kept), a name in UTF-16 up to a zero, and a count of
            // (tag, value) pairs.
            int previewStart = r.Position;
            sections?.Begin("previewHeader", r.Position, "previewName and previewMetadata");
            if (r.UInt32() != PreviewMagic)
            {
                throw new ScmapFormatException("The preview's header is missing", previewStart);
            }
            int previewVersion = r.Int32();
            if (previewVersion != 2)
            {
                throw new ScmapFormatException($"Unknown preview version {previewVersion}, expected 2", previewStart + 4);
            }
            r.Skip(4 + 4);
            string previewName = r.WideString();
            ScmapPreviewMetadata[] previewMetadata = new ScmapPreviewMetadata[r.Count()];
            for (int i = 0; i < previewMetadata.Length; i++)
            {
                previewMetadata[i] = new ScmapPreviewMetadata(r.UInt32(), r.UInt32());
            }
            sections?.End(r.Position);

            sections?.Begin("preview", r.Position, "its length, then a DDS image");
            byte[] preview = r.SizedBytes();
            sections?.End(r.Position);

            sections?.Begin("version", r.Position);
            int version = r.Int32();
            sections?.End(r.Position);
            if (!SupportedVersions.Contains(version))
            {
                throw new ScmapFormatException($"Unsupported map version {version}", r.Position - 4);
            }

            sections?.Begin("heightmap", r.Position);
            sections?.Add("width", r.Position, 4);
            int width = r.Int32();
            sections?.Add("height", r.Position, 4);
            int height = r.Int32();
            sections?.Add("scale", r.Position, 4);
            float heightScale = r.Single();
            sections?.Add("samples", r.Position, 2L * (width + 1) * (height + 1),
                $"{width + 1} by {height + 1} unsigned 16-bit heights");
            ushort[] samples = r.UInt16s(checked((width + 1) * (height + 1)));
            ScmapHeightmap heightmap = new ScmapHeightmap(width, height, heightScale, samples);
            sections?.End(r.Position);

            // From version 54 on, a byte says whether the terrain shader is composite.
            bool compositeTerrainShader = false;
            if (version >= 54)
            {
                sections?.Begin("compositeTerrainShader", r.Position);
                compositeTerrainShader = r.Byte() != 0;
                sections?.End(r.Position);
            }

            sections?.Begin("terrainShader", r.Position);
            string terrainShader = r.String();
            sections?.End(r.Position);
            sections?.Begin("backgroundTexture", r.Position);
            string background = r.String();
            sections?.End(r.Position);
            sections?.Begin("skyCubemap", r.Position);
            string skyCubemap = r.String();
            sections?.End(r.Position);

            ScmapCubemap[] cubemaps;
            sections?.Begin("environmentCubemaps", r.Position);
            if (version >= 55)
            {
                sections?.Add("count", r.Position, 4);
                cubemaps = new ScmapCubemap[r.Count()];
                for (int i = 0; i < cubemaps.Length; i++)
                {
                    sections?.Begin($"[{i}]", r.Position);
                    cubemaps[i] = new ScmapCubemap(r.String(), r.String());
                    sections?.End(r.Position);
                }
            }
            else
            {
                cubemaps = [new ScmapCubemap("<default>", r.String())];
            }
            sections?.End(r.Position);

            sections?.Begin("lighting", r.Position);
            ScmapLighting lighting = new ScmapLighting(
                LightingMultiplier: r.Single("lightingMultiplier"),
                SunDirection: r.Vector3("sunDirection"),
                SunAmbience: r.Vector3("sunAmbience"),
                SunColor: r.Vector3("sunColor"),
                ShadowFillColor: r.Vector3("shadowFillColor"),
                SpecularColor: r.Vector4("specularColor"),
                Bloom: r.Single("bloom"),
                FogColor: r.Vector3("fogColor"),
                FogStart: r.Single("fogStart"),
                FogEnd: r.Single("fogEnd"));
            sections?.End(r.Position);

            sections?.Begin("water", r.Position);
            ScmapWater water = ReadWater(ref r);
            sections?.End(r.Position);

            sections?.Begin("waveGenerators", r.Position);
            sections?.Add("count", r.Position, 4);
            ScmapWaveGenerator[] waveGenerators = new ScmapWaveGenerator[r.Count()];
            for (int i = 0; i < waveGenerators.Length; i++)
            {
                sections?.Begin($"[{i}]", r.Position);
                waveGenerators[i] = new ScmapWaveGenerator(
                    Texture: r.String("texture"),
                    Ramp: r.String("ramp"),
                    Position: r.Vector3("position"),
                    Rotation: r.Single("rotation"),
                    Velocity: r.Vector3("velocity"),
                    LifetimeFirst: r.Single("lifetimeFirst"),
                    LifetimeSecond: r.Single("lifetimeSecond"),
                    PeriodFirst: r.Single("periodFirst"),
                    PeriodSecond: r.Single("periodSecond"),
                    ScaleFirst: r.Single("scaleFirst"),
                    ScaleSecond: r.Single("scaleSecond"),
                    FrameCount: r.Single("frameCount"),
                    FrameRateFirst: r.Single("frameRateFirst"),
                    FrameRateSecond: r.Single("frameRateSecond"),
                    StripCount: r.Single("stripCount"));
                sections?.End(r.Position);
            }
            sections?.End(r.Position);

            ScmapMinimap? minimap = null;
            if (version >= 56)
            {
                sections?.Begin("minimap", r.Position);
                minimap = new ScmapMinimap(
                    ContourInterval: r.Int32("contourInterval"),
                    DeepWaterColor: r.UInt32("deepWaterColor"),
                    ContourColor: r.UInt32("contourColor"),
                    ShoreColor: r.UInt32("shoreColor"),
                    LandStartColor: r.UInt32("landStartColor"),
                    LandEndColor: r.UInt32("landEndColor"),
                    ImagerElevationOffset: version >= 57 ? r.Single("imagerElevationOffset") : null);
                sections?.End(r.Position);
            }

            string? tileset = null;
            int? storedLayerCount = null;
            ScmapTerrainLayer[] layers;
            sections?.Begin("layers", r.Position);
            if (version >= 54)
            {
                // Ten albedo textures come first, then nine normal maps: the top layer has none.
                (string Path, float Scale)[] albedos = new (string, float)[10];
                sections?.Begin("albedos", r.Position, "the albedo and albedoScale of each layer");
                for (int i = 0; i < albedos.Length; i++)
                {
                    sections?.Begin($"[{i}]", r.Position);
                    albedos[i] = (r.String(), r.Single());
                    sections?.End(r.Position);
                }
                sections?.End(r.Position);

                layers = new ScmapTerrainLayer[albedos.Length];
                sections?.Begin("normals", r.Position, "the normal and normalScale of each layer but the last");
                for (int i = 0; i < layers.Length; i++)
                {
                    if (i < layers.Length - 1)
                    {
                        sections?.Begin($"[{i}]", r.Position);
                    }
                    (string normal, float normalScale) = i < layers.Length - 1 ? (r.String(), r.Single()) : ("", 0f);
                    layers[i] = new ScmapTerrainLayer(albedos[i].Path, albedos[i].Scale, normal, normalScale);
                    if (i < layers.Length - 1)
                    {
                        sections?.End(r.Position);
                    }
                }
                sections?.End(r.Position);
            }
            else
            {
                // A string and a number the engine discards come first, then always six layers.
                sections?.Begin("tileset", r.Position);
                tileset = r.String();
                sections?.End(r.Position);
                sections?.Begin("storedLayerCount", r.Position);
                storedLayerCount = r.Int32();
                sections?.End(r.Position);
                layers = new ScmapTerrainLayer[Version53LayerCount];
                for (int i = 0; i < layers.Length; i++)
                {
                    sections?.Begin($"[{i}]", r.Position);
                    string albedo = r.String();
                    string normal = r.String();
                    layers[i] = new ScmapTerrainLayer(albedo, r.Single(), normal, r.Single());
                    sections?.End(r.Position);
                }
            }
            sections?.End(r.Position);

            // The decal manager's counters: the next decal id and the next decal group id.
            sections?.Begin("nextDecalId", r.Position);
            int nextDecalId = r.Int32();
            sections?.End(r.Position);
            sections?.Begin("nextDecalGroupId", r.Position);
            int nextDecalGroupId = r.Int32();
            sections?.End(r.Position);

            sections?.Begin("decals", r.Position);
            sections?.Add("count", r.Position, 4);
            ScmapDecal[] decals = new ScmapDecal[r.Count()];
            for (int i = 0; i < decals.Length; i++)
            {
                sections?.Begin($"[{i}]", r.Position);
                int id = r.Int32("id");
                int type = r.Int32("type");
                sections?.Begin("textures", r.Position);
                string[] textures = new string[r.Count("count")];
                for (int t = 0; t < textures.Length; t++)
                {
                    sections?.Begin($"[{t}]", r.Position, "its length, then the path");
                    textures[t] = r.String(r.Count());
                    sections?.End(r.Position);
                }
                sections?.End(r.Position);
                decals[i] = new ScmapDecal(
                    Id: id,
                    Type: type,
                    Textures: textures,
                    Scale: r.Vector3("scale"),
                    Position: r.Vector3("position"),
                    Rotation: r.Vector3("rotation"),
                    CutOffLod: r.Single("cutOffLod"),
                    NearCutOffLod: r.Single("nearCutOffLod"),
                    OwnerArmy: r.Int32("ownerArmy"));
                sections?.End(r.Position);
            }
            sections?.End(r.Position);

            sections?.Begin("decalGroups", r.Position);
            sections?.Add("count", r.Position, 4);
            ScmapDecalGroup[] decalGroups = new ScmapDecalGroup[r.Count()];
            for (int i = 0; i < decalGroups.Length; i++)
            {
                sections?.Begin($"[{i}]", r.Position);
                int id = r.Int32("id");
                string name = r.String("name");
                sections?.Begin("decalIds", r.Position);
                int[] decalIds = new int[r.Count("count")];
                for (int d = 0; d < decalIds.Length; d++)
                {
                    decalIds[d] = r.Int32($"[{d}]");
                }
                sections?.End(r.Position);
                decalGroups[i] = new ScmapDecalGroup(id, name, decalIds);
                sections?.End(r.Position);
            }
            sections?.End(r.Position);

            // The normal map is the size of its tiles (at most 2048 by 2048), then the tiles, which the
            // engine skips (it makes the normal map from the heightmap).
            sections?.Begin("normalMapTileWidth", r.Position);
            int normalMapTileWidth = r.Int32();
            sections?.End(r.Position);
            sections?.Begin("normalMapTileHeight", r.Position);
            int normalMapTileHeight = r.Int32();
            sections?.End(r.Position);
            sections?.Begin("normalMaps", r.Position);
            sections?.Add("count", r.Position, 4);
            byte[][] normalMaps = new byte[r.Count()][];
            for (int i = 0; i < normalMaps.Length; i++)
            {
                sections?.Begin($"[{i}]", r.Position, "its length, then a DDS image");
                normalMaps[i] = r.SizedBytes();
                sections?.End(r.Position);
            }
            sections?.End(r.Position);

            byte[][] stratumMasks;
            sections?.Begin("stratumMasks", r.Position);
            if (version >= 54)
            {
                stratumMasks = new byte[2][];
                for (int i = 0; i < stratumMasks.Length; i++)
                {
                    sections?.Begin($"[{i}]", r.Position, "its length, then a DDS image");
                    stratumMasks[i] = r.SizedBytes();
                    sections?.End(r.Position);
                }
            }
            else
            {
                sections?.Add("count", r.Position, 4);
                stratumMasks = new byte[r.Count()][];
                for (int i = 0; i < stratumMasks.Length; i++)
                {
                    sections?.Begin($"[{i}]", r.Position, "its length, then a DDS image");
                    stratumMasks[i] = r.SizedBytes();
                    sections?.End(r.Position);
                }
            }
            sections?.End(r.Position);

            // A count of water maps follows, of which the engine uses the first.
            int waterMapStart = r.Position;
            sections?.Add("waterMapCount", r.Position, 4, "waterMap and the extraWaterMaps");
            int waterMapCount = r.Count();
            if (waterMapCount == 0)
            {
                throw new ScmapFormatException("The map has no water map", waterMapStart);
            }
            sections?.Begin("waterMap", r.Position, "its length, then a DDS image");
            byte[] waterMap = r.SizedBytes();
            sections?.End(r.Position);
            byte[][] extraWaterMaps = new byte[waterMapCount - 1][];
            if (extraWaterMaps.Length > 0)
            {
                sections?.Begin("extraWaterMaps", r.Position);
            }
            for (int i = 0; i < extraWaterMaps.Length; i++)
            {
                sections?.Begin($"[{i}]", r.Position, "its length, then a DDS image");
                extraWaterMaps[i] = r.SizedBytes();
                sections?.End(r.Position);
            }
            if (extraWaterMaps.Length > 0)
            {
                sections?.End(r.Position);
            }

            // The masks and the terrain types follow the heightmap's size, whatever the normal map's.
            int halfSize = checked(width / 2 * (height / 2));
            string halfSizeDetail = $"{width / 2} by {height / 2} bytes";
            sections?.Add("waterFoamMask", r.Position, halfSize, halfSizeDetail);
            byte[] foam = r.Bytes(halfSize);
            sections?.Add("waterFlatnessMask", r.Position, halfSize, halfSizeDetail);
            byte[] flatness = r.Bytes(halfSize);
            sections?.Add("waterDepthBiasMask", r.Position, halfSize, halfSizeDetail);
            byte[] depthBias = r.Bytes(halfSize);
            sections?.Add("terrainTypes", r.Position, (long)width * height, $"{width} by {height} bytes");
            byte[] terrainTypes = r.Bytes(checked(width * height));

            ScmapSkybox? skybox = null;
            ScmapCartographicDecalBatch[] cartographicDecals = [];
            if (version >= 58)
            {
                sections?.Begin("skybox", r.Position);
                skybox = ReadSkybox(ref r);
                sections?.End(r.Position);
            }
            if (version >= 59)
            {
                sections?.Begin("cartographicDecals", r.Position);
                cartographicDecals = ReadCartographicDecals(ref r, version, sections);
                sections?.End(r.Position);
            }

            sections?.Begin("props", r.Position);
            sections?.Add("count", r.Position, 4);
            ScmapProp[] props = new ScmapProp[r.Count()];
            for (int i = 0; i < props.Length; i++)
            {
                sections?.Begin($"[{i}]", r.Position);
                props[i] = new ScmapProp(
                    Blueprint: r.String("blueprint"),
                    Position: r.Vector3("position"),
                    RotationX: r.Vector3("rotationX"),
                    RotationY: r.Vector3("rotationY"),
                    RotationZ: r.Vector3("rotationZ"),
                    Scale: r.Vector3("scale"));
                sections?.End(r.Position);
            }
            sections?.End(r.Position);

            if (r.Remaining != 0)
            {
                throw new ScmapFormatException($"{r.Remaining} bytes after the props", r.Position);
            }

            return new Scmap
            {
                Version = version,
                PreviewName = previewName,
                PreviewMetadata = previewMetadata,
                Preview = preview,
                Heightmap = heightmap,
                TerrainShader = terrainShader,
                CompositeTerrainShader = compositeTerrainShader,
                BackgroundTexture = background,
                SkyCubemap = skyCubemap,
                EnvironmentCubemaps = cubemaps,
                Lighting = lighting,
                Water = water,
                WaveGenerators = waveGenerators,
                Minimap = minimap,
                Tileset = tileset,
                StoredLayerCount = storedLayerCount,
                Layers = layers,
                NextDecalId = nextDecalId,
                NextDecalGroupId = nextDecalGroupId,
                Decals = decals,
                DecalGroups = decalGroups,
                NormalMapTileWidth = normalMapTileWidth,
                NormalMapTileHeight = normalMapTileHeight,
                NormalMaps = normalMaps,
                StratumMasks = stratumMasks,
                WaterMap = waterMap,
                ExtraWaterMaps = extraWaterMaps,
                WaterFoamMask = foam,
                WaterFlatnessMask = flatness,
                WaterDepthBiasMask = depthBias,
                TerrainTypes = terrainTypes,
                Skybox = skybox,
                CartographicDecals = cartographicDecals,
                Props = props,
            };
        }

        /// <summary>
        /// The first four bytes of the preview's header.
        /// </summary>
        internal const uint PreviewMagic = 0xbeeffeed;

        /// <summary>
        /// The layers a version 53 map holds: the engine always reads six.
        /// </summary>
        internal const int Version53LayerCount = 6;

        /// <summary>
        /// The decals of the strategic view (<c>Cartographic::ReadDecals</c> and
        /// <c>CartographicDecalBatch::Read</c> in Draiget/faf-re, <c>src/sdk/moho/render/Cartographic.cpp</c>):
        /// a count of batches; each a technique (from version 60 on), a texture and a count of decals of
        /// nine numbers each.
        /// </summary>
        private static ScmapCartographicDecalBatch[] ReadCartographicDecals(ref Reader r, int version, SectionRecorder? sections)
        {
            sections?.Add("count", r.Position, 4);
            ScmapCartographicDecalBatch[] batches = new ScmapCartographicDecalBatch[r.Count()];
            for (int i = 0; i < batches.Length; i++)
            {
                sections?.Begin($"[{i}]", r.Position);
                string technique = version >= 60 ? r.String() : ScmapCartographicDecalBatch.DefaultTechnique;
                string texture = r.String();
                ScmapCartographicDecal[] decals = new ScmapCartographicDecal[r.Count()];
                for (int d = 0; d < decals.Length; d++)
                {
                    float[] values = new float[ScmapCartographicDecal.ValueCount];
                    for (int v = 0; v < values.Length; v++)
                    {
                        values[v] = r.Single();
                    }
                    decals[d] = new ScmapCartographicDecal(values);
                }
                batches[i] = new ScmapCartographicDecalBatch(technique, texture, decals);
                sections?.End(r.Position);
            }
            return batches;
        }

        private static ScmapWater ReadWater(ref Reader r)
        {
            // Any byte other than 0 means water to the engine.
            bool hasWater = r.Byte("hasWater") != 0;
            float elevation = r.Single("elevation");
            float elevationDeep = r.Single("elevationDeep");
            float elevationAbyss = r.Single("elevationAbyss");
            Vector3 surfaceColor = r.Vector3("surfaceColor");
            Vector2 colorLerp = r.Vector2("colorLerp");
            float refractionScale = r.Single("refractionScale");
            float fresnelBias = r.Single("fresnelBias");
            float fresnelPower = r.Single("fresnelPower");
            float unitReflection = r.Single("unitReflection");
            float skyReflection = r.Single("skyReflection");
            float sunShininess = r.Single("sunShininess");
            float sunStrength = r.Single("sunStrength");
            Vector3 sunDirection = r.Vector3("sunDirection");
            Vector3 sunColor = r.Vector3("sunColor");
            float sunReflection = r.Single("sunReflection");
            float sunGlow = r.Single("sunGlow");
            string cubemap = r.String("cubemap");
            string waterRamp = r.String("waterRamp");

            // The four repeats come first, then the movement and texture of each layer.
            float[] repeats =
            [
                r.Single("waveTextures[0].normalRepeat"),
                r.Single("waveTextures[1].normalRepeat"),
                r.Single("waveTextures[2].normalRepeat"),
                r.Single("waveTextures[3].normalRepeat"),
            ];
            ScmapWaveTexture[] waveTextures = new ScmapWaveTexture[repeats.Length];
            for (int i = 0; i < waveTextures.Length; i++)
            {
                waveTextures[i] = new ScmapWaveTexture(
                    repeats[i],
                    r.Vector2($"waveTextures[{i}].normalMovement"),
                    r.String($"waveTextures[{i}].texture"));
            }

            return new ScmapWater
            {
                HasWater = hasWater,
                Elevation = elevation,
                ElevationDeep = elevationDeep,
                ElevationAbyss = elevationAbyss,
                SurfaceColor = surfaceColor,
                ColorLerp = colorLerp,
                RefractionScale = refractionScale,
                FresnelBias = fresnelBias,
                FresnelPower = fresnelPower,
                UnitReflection = unitReflection,
                SkyReflection = skyReflection,
                SunShininess = sunShininess,
                SunStrength = sunStrength,
                SunDirection = sunDirection,
                SunColor = sunColor,
                SunReflection = sunReflection,
                SunGlow = sunGlow,
                Cubemap = cubemap,
                WaterRamp = waterRamp,
                WaveTextures = waveTextures,
            };
        }

        private static ScmapSkybox ReadSkybox(ref Reader r)
        {
            Vector3 position = r.Vector3("position");
            float horizonHeight = r.Single("horizonHeight");
            float scale = r.Single("scale");
            float subtractHeight = r.Single("subtractHeight");
            int subdivisionsAxis = r.Int32("subdivisionsAxis");
            int subdivisionsHeight = r.Int32("subdivisionsHeight");
            float zenithHeight = r.Single("zenithHeight");
            Vector3 horizonColor = r.Vector3("horizonColor");
            Vector3 zenithColor = r.Vector3("zenithColor");
            float decalGlowMultiplier = r.Single("decalGlowMultiplier");
            string albedo = r.String("albedo");
            string glow = r.String("glow");

            r.Fields?.Begin("planets", r.Position);
            ScmapPlanet[] planets = new ScmapPlanet[r.Count("count")];
            for (int i = 0; i < planets.Length; i++)
            {
                r.Fields?.Begin($"[{i}]", r.Position);
                planets[i] = new ScmapPlanet(r.Vector3("position"), r.Single("rotation"), r.Vector2("scale"), r.Vector4("uv"));
                r.Fields?.End(r.Position);
            }
            r.Fields?.End(r.Position);

            string cumulusLightRamp = r.String("cumulusLightRamp");
            string cumulusDispersionRamp = r.String("cumulusDispersionRamp");
            string cumulusTexture = r.String("cumulusTexture");
            float cirrusMultiplier = r.Single("cirrusMultiplier");
            Vector3 cirrusColor = r.Vector3("cirrusColor");
            string cirrusTexture = r.String("cirrusTexture");

            // A count the engine ignores comes first: it always reads four layers.
            r.Fields?.Begin("cirrusLayers", r.Position);
            r.Fields?.Add("count", r.Position, 4, "ignored by the engine, which reads four layers");
            r.Skip(4);
            ScmapCirrusLayer[] cirrusLayers = new ScmapCirrusLayer[ScmapSkybox.CirrusLayerCount];
            for (int i = 0; i < cirrusLayers.Length; i++)
            {
                r.Fields?.Begin($"[{i}]", r.Position);
                cirrusLayers[i] = new ScmapCirrusLayer(r.Vector2("frequency"), r.Single("speed"), r.Vector2("direction"));
                r.Fields?.End(r.Position);
            }
            r.Fields?.End(r.Position);

            return new ScmapSkybox
            {
                Position = position,
                HorizonHeight = horizonHeight,
                Scale = scale,
                SubtractHeight = subtractHeight,
                SubdivisionsAxis = subdivisionsAxis,
                SubdivisionsHeight = subdivisionsHeight,
                ZenithHeight = zenithHeight,
                HorizonColor = horizonColor,
                ZenithColor = zenithColor,
                DecalGlowMultiplier = decalGlowMultiplier,
                Albedo = albedo,
                Glow = glow,
                Planets = planets,
                CumulusLightRamp = cumulusLightRamp,
                CumulusDispersionRamp = cumulusDispersionRamp,
                CumulusTexture = cumulusTexture,
                CirrusMultiplier = cirrusMultiplier,
                CirrusColor = cirrusColor,
                CirrusTexture = cirrusTexture,
                CirrusLayers = cirrusLayers,
            };
        }

        /// <summary>
        /// Little-endian reads over the map's bytes that report where a truncated file ends. A read given a
        /// field's name notes where it read that field in <see cref="Fields"/>, when there is one.
        /// </summary>
        private ref struct Reader(ReadOnlySpan<byte> bytes)
        {
            private readonly ReadOnlySpan<byte> _bytes = bytes;

            public int Position { get; private set; }

            /// <summary>
            /// Where the parts read are noted (see <see cref="ReadSections"/>); null in a normal parse.
            /// </summary>
            public SectionRecorder? Fields { get; init; }

            private readonly void Note(string field, int start) => Fields?.Add(field, start, Position - start);

            public byte Byte(string field)
            {
                int start = Position;
                byte value = Byte();
                Note(field, start);
                return value;
            }

            public int Int32(string field)
            {
                int start = Position;
                int value = Int32();
                Note(field, start);
                return value;
            }

            public uint UInt32(string field)
            {
                int start = Position;
                uint value = UInt32();
                Note(field, start);
                return value;
            }

            public float Single(string field)
            {
                int start = Position;
                float value = Single();
                Note(field, start);
                return value;
            }

            public int Count(string field)
            {
                int start = Position;
                int value = Count();
                Note(field, start);
                return value;
            }

            public Vector2 Vector2(string field)
            {
                int start = Position;
                Vector2 value = Vector2();
                Note(field, start);
                return value;
            }

            public Vector3 Vector3(string field)
            {
                int start = Position;
                Vector3 value = Vector3();
                Note(field, start);
                return value;
            }

            public Vector4 Vector4(string field)
            {
                int start = Position;
                Vector4 value = Vector4();
                Note(field, start);
                return value;
            }

            public string String(string field)
            {
                int start = Position;
                string value = String();
                Note(field, start);
                return value;
            }

            /// <summary>
            /// An embedded file: its length in bytes, then its bytes (a DDS image in every map), noted as
            /// <c>size</c> and <c>file</c>.
            /// </summary>
            public byte[] SizedBytes()
            {
                int length = Count("size");
                int start = Position;
                byte[] value = Bytes(length);
                Note("file", start);
                return value;
            }

            public readonly int Remaining => _bytes.Length - Position;

            private ReadOnlySpan<byte> Take(int length)
            {
                if (length < 0 || length > Remaining)
                {
                    throw new ScmapFormatException($"Unexpected end of the file (needed {length} bytes, {Remaining} left)", Position);
                }
                ReadOnlySpan<byte> slice = _bytes.Slice(Position, length);
                Position += length;
                return slice;
            }

            public void Skip(int length) => Take(length);

            public byte Byte() => Take(1)[0];

            public int Int32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

            public uint UInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));

            public float Single() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));

            /// <summary>
            /// A count or length, which cannot be negative.
            /// </summary>
            public int Count()
            {
                int start = Position;
                int count = Int32();
                if (count < 0)
                {
                    throw new ScmapFormatException($"Negative count {count}", start);
                }
                return count;
            }

            public Vector2 Vector2() => new Vector2(Single(), Single());

            public Vector3 Vector3() => new Vector3(Single(), Single(), Single());

            public Vector4 Vector4() => new Vector4(Single(), Single(), Single(), Single());

            public byte[] Bytes(int length) => Take(length).ToArray();

            public ushort[] UInt16s(int count)
            {
                ReadOnlySpan<byte> raw = Take(checked(count * 2));
                ushort[] values = new ushort[count];
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(i * 2, 2));
                }
                return values;
            }

            /// <summary>
            /// A string that ends with a zero byte.
            /// </summary>
            public string String()
            {
                int end = _bytes[Position..].IndexOf((byte)0);
                if (end < 0)
                {
                    throw new ScmapFormatException("Unexpected end of the file in a string", Position);
                }
                string text = Encoding.UTF8.GetString(Take(end));
                Position++;
                return text;
            }

            /// <summary>
            /// A string of 16-bit characters that ends with a zero character.
            /// </summary>
            public string WideString()
            {
                StringBuilder text = new StringBuilder();
                for (ushort c = UInt16(); c != 0; c = UInt16())
                {
                    text.Append((char)c);
                }
                return text.ToString();
            }

            public ushort UInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));

            /// <summary>
            /// A string of a known length, without a zero byte.
            /// </summary>
            public string String(int length) => Encoding.UTF8.GetString(Take(length));
        }
    }
}
