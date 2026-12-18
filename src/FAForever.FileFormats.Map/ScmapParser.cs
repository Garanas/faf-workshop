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
            Reader r = new Reader(bytes);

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
            byte[] preview = r.Bytes(r.Count());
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
                LightingMultiplier: r.Single(),
                SunDirection: r.Vector3(),
                SunAmbience: r.Vector3(),
                SunColor: r.Vector3(),
                ShadowFillColor: r.Vector3(),
                SpecularColor: r.Vector4(),
                Bloom: r.Single(),
                FogColor: r.Vector3(),
                FogStart: r.Single(),
                FogEnd: r.Single());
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
                    Texture: r.String(),
                    Ramp: r.String(),
                    Position: r.Vector3(),
                    Rotation: r.Single(),
                    Velocity: r.Vector3(),
                    LifetimeFirst: r.Single(),
                    LifetimeSecond: r.Single(),
                    PeriodFirst: r.Single(),
                    PeriodSecond: r.Single(),
                    ScaleFirst: r.Single(),
                    ScaleSecond: r.Single(),
                    FrameCount: r.Single(),
                    FrameRateFirst: r.Single(),
                    FrameRateSecond: r.Single(),
                    StripCount: r.Single());
                sections?.End(r.Position);
            }
            sections?.End(r.Position);

            ScmapMinimap? minimap = null;
            if (version >= 56)
            {
                sections?.Begin("minimap", r.Position);
                minimap = new ScmapMinimap(
                    ContourInterval: r.Int32(),
                    DeepWaterColor: r.UInt32(),
                    ContourColor: r.UInt32(),
                    ShoreColor: r.UInt32(),
                    LandStartColor: r.UInt32(),
                    LandEndColor: r.UInt32(),
                    ImagerElevationOffset: version >= 57 ? r.Single() : null);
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
                int id = r.Int32();
                int type = r.Int32();
                string[] textures = new string[r.Count()];
                for (int t = 0; t < textures.Length; t++)
                {
                    textures[t] = r.String(r.Count());
                }
                decals[i] = new ScmapDecal(
                    Id: id,
                    Type: type,
                    Textures: textures,
                    Scale: r.Vector3(),
                    Position: r.Vector3(),
                    Rotation: r.Vector3(),
                    CutOffLod: r.Single(),
                    NearCutOffLod: r.Single(),
                    OwnerArmy: r.Int32());
                sections?.End(r.Position);
            }
            sections?.End(r.Position);

            sections?.Begin("decalGroups", r.Position);
            sections?.Add("count", r.Position, 4);
            ScmapDecalGroup[] decalGroups = new ScmapDecalGroup[r.Count()];
            for (int i = 0; i < decalGroups.Length; i++)
            {
                sections?.Begin($"[{i}]", r.Position);
                int id = r.Int32();
                string name = r.String();
                int[] decalIds = new int[r.Count()];
                for (int d = 0; d < decalIds.Length; d++)
                {
                    decalIds[d] = r.Int32();
                }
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
                normalMaps[i] = r.Bytes(r.Count());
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
                    stratumMasks[i] = r.Bytes(r.Count());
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
                    stratumMasks[i] = r.Bytes(r.Count());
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
            byte[] waterMap = r.Bytes(r.Count());
            sections?.End(r.Position);
            byte[][] extraWaterMaps = new byte[waterMapCount - 1][];
            if (extraWaterMaps.Length > 0)
            {
                sections?.Begin("extraWaterMaps", r.Position);
            }
            for (int i = 0; i < extraWaterMaps.Length; i++)
            {
                sections?.Begin($"[{i}]", r.Position, "its length, then a DDS image");
                extraWaterMaps[i] = r.Bytes(r.Count());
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
                    Blueprint: r.String(),
                    Position: r.Vector3(),
                    RotationX: r.Vector3(),
                    RotationY: r.Vector3(),
                    RotationZ: r.Vector3(),
                    Scale: r.Vector3());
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
            bool hasWater = r.Byte() != 0;
            float elevation = r.Single();
            float elevationDeep = r.Single();
            float elevationAbyss = r.Single();
            Vector3 surfaceColor = r.Vector3();
            Vector2 colorLerp = r.Vector2();
            float refractionScale = r.Single();
            float fresnelBias = r.Single();
            float fresnelPower = r.Single();
            float unitReflection = r.Single();
            float skyReflection = r.Single();
            float sunShininess = r.Single();
            float sunStrength = r.Single();
            Vector3 sunDirection = r.Vector3();
            Vector3 sunColor = r.Vector3();
            float sunReflection = r.Single();
            float sunGlow = r.Single();
            string cubemap = r.String();
            string waterRamp = r.String();

            // The four repeats come first, then the movement and texture of each layer.
            float[] repeats = [r.Single(), r.Single(), r.Single(), r.Single()];
            ScmapWaveTexture[] waveTextures = new ScmapWaveTexture[repeats.Length];
            for (int i = 0; i < waveTextures.Length; i++)
            {
                waveTextures[i] = new ScmapWaveTexture(repeats[i], r.Vector2(), r.String());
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
            Vector3 position = r.Vector3();
            float horizonHeight = r.Single();
            float scale = r.Single();
            float subtractHeight = r.Single();
            int subdivisionsAxis = r.Int32();
            int subdivisionsHeight = r.Int32();
            float zenithHeight = r.Single();
            Vector3 horizonColor = r.Vector3();
            Vector3 zenithColor = r.Vector3();
            float decalGlowMultiplier = r.Single();
            string albedo = r.String();
            string glow = r.String();

            ScmapPlanet[] planets = new ScmapPlanet[r.Count()];
            for (int i = 0; i < planets.Length; i++)
            {
                planets[i] = new ScmapPlanet(r.Vector3(), r.Single(), r.Vector2(), r.Vector4());
            }

            string cumulusLightRamp = r.String();
            string cumulusDispersionRamp = r.String();
            string cumulusTexture = r.String();
            float cirrusMultiplier = r.Single();
            Vector3 cirrusColor = r.Vector3();
            string cirrusTexture = r.String();

            // A count the engine ignores comes first: it always reads four layers.
            r.Skip(4);
            ScmapCirrusLayer[] cirrusLayers = new ScmapCirrusLayer[ScmapSkybox.CirrusLayerCount];
            for (int i = 0; i < cirrusLayers.Length; i++)
            {
                cirrusLayers[i] = new ScmapCirrusLayer(r.Vector2(), r.Single(), r.Vector2());
            }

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
        /// Little-endian reads over the map's bytes that report where a truncated file ends.
        /// </summary>
        private ref struct Reader(ReadOnlySpan<byte> bytes)
        {
            private readonly ReadOnlySpan<byte> _bytes = bytes;

            public int Position { get; private set; }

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
