namespace FAForever.MapEditor.App.Rendering.Gpu;

/// <summary>
/// The shaders of the objects on the map in the 3D view: the models of props and units, lit by the
/// map's sun as the terrain is, and the markers' symbols.
/// </summary>
internal static class ObjectShaders
{
    /// <summary>
    /// A model, drawn once per object: each instance is the object's placement as four rows of a
    /// matrix (a point is <c>x · row0 + y · row1 + z · row2 + row3</c>); the first row's fourth
    /// value is how strongly it is highlighted (0 or 1), the second row's whether it is a wreck
    /// (user story U-5: 1, drawn grey and dark), both of which a placement leaves 0; the third
    /// row's fourth value is the army's index for the team colour (0 for none; see
    /// <see cref="ObjectRenderer.ArmyIndexOf"/>). A vertex has a position, a normal, the first
    /// texture coordinates, then (after the instance's four rows, at locations 3 to 6) a tangent,
    /// a binormal and the second texture coordinates.
    /// </summary>
    public static string ModelVertex(bool es) => TerrainShaders.Header(es) + """
        layout(location = 0) in vec3 aPosition;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec2 aUv;
        layout(location = 3) in vec4 iRow0;
        layout(location = 4) in vec4 iRow1;
        layout(location = 5) in vec4 iRow2;
        layout(location = 6) in vec4 iRow3;
        layout(location = 7) in vec3 aTangent;
        layout(location = 8) in vec3 aBinormal;
        layout(location = 9) in vec2 aUv1;
        uniform mat4 uViewProjection;
        out vec3 vNormal;
        out vec3 vTangent;
        out vec3 vBinormal;
        out vec3 vWorld;
        out vec2 vUv;
        out vec2 vUv1;
        out float vHighlight;
        out float vWreck;
        flat out int vArmy;

        vec3 unitOf(vec3 direction)
        {
            float length2 = dot(direction, direction);
            return length2 > 1e-12 ? direction * inversesqrt(length2) : vec3(0.0);
        }

        void main()
        {
            vec3 world = aPosition.x * iRow0.xyz + aPosition.y * iRow1.xyz + aPosition.z * iRow2.xyz + iRow3.xyz;
            // unit length per vertex (the instance's rows may scale), so the pixel interpolates unit directions as
            // MeshPreview does; a vertex without a tangent or binormal passes a zero vector on
            vNormal = unitOf(aNormal.x * iRow0.xyz + aNormal.y * iRow1.xyz + aNormal.z * iRow2.xyz);
            vTangent = unitOf(aTangent.x * iRow0.xyz + aTangent.y * iRow1.xyz + aTangent.z * iRow2.xyz);
            vBinormal = unitOf(aBinormal.x * iRow0.xyz + aBinormal.y * iRow1.xyz + aBinormal.z * iRow2.xyz);
            vWorld = world;
            vUv = aUv;
            vUv1 = aUv1;
            vArmy = int(iRow2.w + 0.5);
            vHighlight = iRow0.w;
            vWreck = iRow1.w;
            gl_Position = uViewProjection * vec4(world, 1.0);
        }
        """;

    /// <summary>
    /// A model's pixel as the game shades it: <c>effects/mesh.fx</c>'s pixel shader of the level's shader
    /// (<c>uShader</c>, a <see cref="MeshPreview"/>'s <c>PreviewShader</c>), a port of the formulas of
    /// <see cref="MeshPreview"/> line by line (its <c>Shade</c>, <c>NormalMapped</c>, <c>Uef</c>, <c>Aeon</c>,
    /// <c>Cybran</c>, <c>Seraphim</c>, <c>Pbr</c>, <c>EnvironmentBrdf</c> and the normal map's <c>Apply</c>),
    /// lit by the map's sun, ambience and shadow fill, reflecting the environment cube, the army's colour where
    /// the textures mark the team colour. The albedo is cut out below the shader's alpha reference and the
    /// lighting is two-sided (leaves and thin parts show their back; cut-out foliage has its normals leaning up,
    /// as a crown takes the light). A wreck has no team colour, is grey and darker, and a highlight mixes in
    /// its colour; the ghost's alpha comes last.
    /// </summary>
    public static string ModelFragment(bool es) => TerrainShaders.Header(es) + TerrainShaders.Lighting + """
        in vec3 vNormal;
        in vec3 vTangent;
        in vec3 vBinormal;
        in vec3 vWorld;
        in vec2 vUv;
        in vec2 vUv1;
        in float vHighlight;
        in float vWreck;
        flat in int vArmy;
        out vec4 outColor;
        uniform sampler2D uAlbedo;
        // the normal map (unit 2; the game's x in green, y in alpha), the specular map (unit 3; the units'
        // material, the team colour's mask in alpha) and the cube map units reflect (unit 4); a model
        // without a map is given a flat normal, black specular and the gradient cube
        uniform sampler2D uNormals;
        uniform sampler2D uSpecular;
        uniform samplerCube uEnvironment;
        // the team colour by the army index of the instance (0 unused: white)
        uniform vec3 uArmyColours[18];
        // the map's specular colour (its lighting's; the game's shaders do not read it) and the camera
        uniform vec4 uSpecularColor;
        uniform vec3 uEye;
        // the alpha below which a pixel is cut out; below 0 for none
        uniform float uAlphaTest;
        // 1 for foliage (the model has leaves), whose normals lean up; 0 for the rest
        uniform float uFoliage;
        uniform vec3 uHighlight;
        // the alpha the model is drawn with: 1, or less for the ghost of a unit to be placed (U-12)
        uniform float uGhostAlpha;
        // what the albedo is multiplied with: white for a model, the theme's colour for the box of a missing one
        uniform vec3 uColor;
        // how the game shades the level: the value of MeshPreview's PreviewShader (0 VertexNormal, 1
        // NormalMapped, 2 Uef, 3 Aeon, 4 Cybran, 5 Seraphim)
        uniform int uShader;

        // mesh.fx: NormalMappedPhongCoeff, a constant of the file, not the map's specular colour
        const vec3 PhongCoefficient = vec3(0.6, 0.8, 0.9);
        // the mipmap level the cube map is read at for the light a rough surface reflects and for the light it
        // diffuses (the game reads blurred levels of its environment for both)
        const float ReflectionBlur = 6.0;
        const float IrradianceLevel = 5.0;
        // 1 reads those levels; 0 reads the cube sharp, as MeshPreview does (the check against it, 3d.probe)
        uniform float uEnvironmentBlur;

        float saturate1(float value)
        {
            return clamp(value, 0.0, 1.0);
        }

        float mapRange(float value, float min1, float max1, float min2, float max2)
        {
            return (value - min1) / (max1 - min1) * (max2 - min2) + min2;
        }

        float logistic(float x, float x0, float k, float l, float m)
        {
            return l / (1.0 + pow(2.71828, -k * (m * x - x0)));
        }

        // ComputeLight without shadows, for the cosine of the angle to the sun
        vec3 lightOfDot(float dotLightNormal)
        {
            vec3 light = uSunColor * saturate1(dotLightNormal) + uSunAmbience;
            return uLightMultiplier * light + (vec3(1.0) - light) * uShadowFill;
        }

        vec3 environmentAt(vec3 direction, float level)
        {
            return textureLod(uEnvironment, direction, level).rgb;
        }

        // Karis' analytic fit of the lookup texture of the light the environment reflects: scale and bias
        vec2 environmentBrdf(float nDotV, float roughness)
        {
            vec4 r = roughness * vec4(-1.0, -0.0275, -0.572, 0.022) + vec4(1.0, 0.0425, 1.04, -0.04);
            float a004 = min(r.x * r.x, pow(2.0, -9.28 * nDotV)) * r.x + r.y;
            return vec2(-1.04 * a004 + r.z, 1.04 * a004 + r.w);
        }

        // mesh.fx's PBR: Cook-Torrance light of the sun, and the environment's light reflected and diffused
        vec3 pbr(vec3 albedo, float metallic, float roughness, vec3 n, float facingSpecular, float ao, vec3 v, vec3 l)
        {
            vec3 reflection = reflect(-v, n);
            vec3 environmentReflection = environmentAt(
                normalize(mix(reflection, n, roughness * roughness)), roughness * ReflectionBlur * uEnvironmentBlur);
            vec3 environmentIrradiance = environmentAt(n, IrradianceLevel * uEnvironmentBlur);
            vec2 brdf = environmentBrdf(abs(dot(n, v)), roughness);
            float scaleBrdf = brdf.x;
            float biasBrdf = brdf.y * 0.5;

            vec3 f0 = mix(vec3(facingSpecular), albedo, metallic);
            vec3 h = normalize(v + l);
            float nDotL = max(dot(n, l), 0.0);
            float nDotV = abs(dot(n, v)) + 0.001;
            vec3 sunLight = uSunColor * uLightMultiplier;

            vec3 f = f0 + (vec3(1.0) - f0) * pow(1.0 - max(dot(h, v), 0.0), 5.0);
            float a2 = roughness * roughness;
            float nDotH = max(dot(n, h), 0.0);
            float denominatorNdf = nDotH * nDotH * (a2 - 1.0) + 1.0;
            float ndf = a2 / (3.14159265 * denominatorNdf * denominatorNdf);
            float k = (roughness + 1.0) * (roughness + 1.0) / 8.0;
            float g = nDotV / (nDotV * (1.0 - k) + k) * (nDotL / (nDotL * (1.0 - k) + k));
            vec3 reflected = 3.14159265 * ndf * g * f / (4.0 * nDotV * nDotL + 0.0001);
            vec3 kD = (vec3(1.0) - f) * (1.0 - metallic);
            vec3 colour = (kD * albedo + reflected) * sunLight * nDotL;

            vec3 kS = f0 + (max(vec3(1.0 - roughness), f0) - f0) * pow(saturate1(1.0 - nDotV), 5.0);
            kD = (vec3(1.0) - kS) * (1.0 - metallic);
            vec3 shadowColour = (vec3(1.0) - (uSunColor * nDotL + uSunAmbience)) * uShadowFill;
            vec3 ambient = uSunAmbience * uLightMultiplier + shadowColour;
            float correction = mix(saturate1((ambient.x + ambient.y + ambient.z) / 3.0), 1.0, nDotL);
            environmentIrradiance = environmentIrradiance * correction + ambient * 0.5;
            environmentReflection = environmentReflection * correction + ambient * 0.15;
            vec3 specular = environmentReflection * (kS * scaleBrdf + vec3(biasBrdf));
            return colour + (kD * environmentIrradiance * albedo + specular) * ao;
        }

        // NormalMappedPS: lit albedo, the environment where the specular map's red is, a highlight where its
        // green is
        vec3 shadeNormalMapped(vec4 albedoTexel, vec4 specular, vec3 normal, vec3 v, vec3 l)
        {
            float phong = saturate1(dot(reflect(-l, normal), v));
            vec3 additive = PhongCoefficient * phong * phong * specular.y;
            vec3 multiplicative = 2.0 * environmentAt(reflect(-v, normal), 0.0) * specular.x;
            return albedoTexel.rgb * (lightOfDot(dot(l, normal)) + multiplicative) + additive;
        }

        // PBR_UEF
        vec3 shadeUef(vec4 albedoTexel, vec4 specular, vec3 normal, vec3 v, vec3 l, vec3 teamColour)
        {
            vec3 albedo = albedoTexel.rgb;
            float ao = 0.5 + logistic(length(albedo) / sqrt(3.0), 0.1, 40.0, 0.5, 2.0);
            float teamMask = min(pow(specular.w * 1.1, 0.6), 1.0);
            float metallic = max(1.0 - teamMask * 2.2, 0.0);
            albedo = mix(albedo, albedo * 1.9, metallic);
            albedo = mix(albedo, teamColour * 0.6, teamMask);
            float cockpit = saturate1((specular.x - 0.65) * 3.0);
            albedo += vec3(cockpit);
            float roughness = specular.y * 0.6 + 0.35 + saturate1(pow(specular.w * 3.7, 0.6)) * 0.3;
            roughness += cockpit - specular.z * 3.0;
            roughness = saturate1(1.0 - roughness);
            vec3 colour = pbr(albedo, metallic, roughness, normal, 0.04, ao, v, l);
            return colour + specular.z * 0.8 * albedo;
        }

        // PBR_Aeon
        vec3 shadeAeon(vec4 albedoTexel, vec4 specular, vec3 normal, vec3 v, vec3 l, vec3 teamColour)
        {
            vec3 albedo = albedoTexel.rgb;
            float fullTeamColour = saturate1(specular.w * 2.5);
            float metallic = specular.x < 0.4
                ? saturate1(mapRange(specular.x, 0.2267, 0.3643, 0.0, 1.0))
                : min(max(mapRange(specular.x, 0.4129, 0.5384, 1.0, 0.0), 0.3), 1.0);
            metallic = saturate1(metallic - fullTeamColour);
            float gloss = specular.y < 0.45
                ? 0.022 * (exp(6.0 * specular.y) - 1.0) + 0.023 + specular.w * 0.2
                : 0.762 * specular.y - 0.014;
            float border = saturate1(mapRange(specular.w, 0.54, 0.6, 0.0, 1.0));
            float darkAreas = saturate1(saturate1(mapRange(specular.x, 0.3, 0.44, 1.0, 0.0)) - length(albedo));
            float roughness = saturate1(mix(gloss, 0.03, border) + darkAreas);
            albedo *= (specular.x + 0.3) * 1.25;
            float power = 1.0 - metallic * 0.95;
            albedo = pow(max(albedo, vec3(0.0)), vec3(power));
            albedo = mix(albedo, teamColour * specular.w * 0.4, fullTeamColour);
            float facing = mix(mix(0.08, 0.0, darkAreas), 0.04, fullTeamColour);
            vec3 colour = pbr(albedo, metallic, roughness, normal, facing, 1.0, v, l);
            return colour + vec3(specular.z) + specular.w * teamColour * 0.5;
        }

        // PBR_Cybran
        vec3 shadeCybran(vec4 albedoTexel, vec4 specular, vec3 normal, vec3 v, vec3 l, vec3 teamColour)
        {
            vec3 albedo = albedoTexel.rgb;
            float metallic = saturate1(specular.x + saturate1(specular.y - 0.1) * 0.87 - specular.w * 2.2);
            float roughness = mix(0.8 * (1.0 - specular.y), mix(0.5, 0.25, specular.y), metallic);
            albedo += vec3(specular.x * 0.1);
            albedo = min(mix(albedo, albedo * 2.3, pow(metallic, 2.5)), vec3(0.9));
            albedo = mix(albedo, teamColour, specular.w);
            vec3 colour = pbr(albedo, metallic, roughness, normal, 0.04, 1.0, v, l);
            return colour + sqrt(max(specular.z - 0.04, 0.0)) * albedo;
        }

        // PBR_Seraphim
        vec3 shadeSeraphim(vec4 albedoTexel, vec4 specular, vec3 normal, vec3 v, vec3 l, vec3 teamColourOfArmy)
        {
            float dotView = saturate1(dot(v, normal));
            dotView = 2.0 * pow(dotView, 6.0) - 2.0 * dotView + 1.5;
            vec3 teamColour = dotView * teamColourOfArmy;
            vec3 whiteness = max(albedoTexel.rgb - vec3(0.4), vec3(0.0));
            float mask = albedoTexel.a;
            vec3 albedo = (vec3(albedoTexel.b, albedoTexel.b, albedoTexel.g) + vec3(0.4, 0.43, 0.47)) * 0.8;
            albedo = mix(albedo, teamColour, mask);
            float roughness = saturate1((1.0 - sqrt(specular.y) + 0.3) * 0.7);
            vec3 colour = pbr(albedo, 1.0, roughness, normal, 0.04, 1.0, v, l);
            colour = mix(colour, teamColour * 0.5, mask - 0.2);
            vec3 emission = vec3(saturate1(specular.z - 0.1)) + teamColour * mask + whiteness * 1.5;
            float glow = saturate1(saturate1(specular.z * 2.0) - mask);
            colour = mix(colour, vec3(specular.z * 2.0), glow);
            return colour + emission * albedo;
        }

        void main()
        {
            vec4 albedoTexel = texture(uAlbedo, vUv);
            if (uAlphaTest >= 0.0)
            {
                // the smaller mipmaps average a leaf texture's holes into alpha below the cut, which
                // would leave a tree seen from afar as its bare trunk: the cut reads the alpha from
                // the first or second level whatever the distance
                vec2 texel = vUv * vec2(textureSize(uAlbedo, 0));
                vec2 dx = dFdx(texel);
                vec2 dy = dFdy(texel);
                float level = 0.5 * log2(max(max(dot(dx, dx), dot(dy, dy)), 1e-8));
                if (textureLod(uAlbedo, vUv, clamp(level, 0.0, 1.0)).a < uAlphaTest)
                {
                    discard;
                }
            }
            albedoTexel.rgb *= uColor;

            // the frame of the surface turned to face the camera: a triangle seen from behind is lit as its front
            vec3 toCamera = normalize(uEye - vWorld);
            float normalLength = length(vNormal);
            vec3 normal = normalLength > 1e-6 ? vNormal / normalLength : toCamera;
            float side = dot(normal, toCamera) < 0.0 ? -1.0 : 1.0;
            normal *= side;
            vec3 tangent = vTangent * side;
            vec3 binormal = vBinormal * side;

            // ComputeNormal: x from the normal map's green along the binormal, y from its alpha along the
            // tangent, z what makes it of length 1 along the normal; it reads the second texture coordinates.
            // A vertex without tangent and binormal keeps the vertex's normal.
            vec3 shadingNormal = normal;
            if (uShader != 0)
            {
                vec4 mapTexel = texture(uNormals, vUv1);
                float x = 2.0 * mapTexel.g - 1.0;
                float y = 2.0 * mapTexel.a - 1.0;
                float z = sqrt(max(0.0, 1.0 - x * x - y * y));
                vec3 mapped = x * binormal + y * tangent + z * normal;
                float mappedLength = length(mapped);
                shadingNormal = mappedLength > 1e-6 ? mapped / mappedLength : normal;
            }
            if (uFoliage > 0.5)
            {
                // foliage: cards of leaves stand at every angle, and lit by their own normals most face
                // away from a high sun and show black; a crown takes the light as a whole, so its
                // normals lean half way up
                shadingNormal = normalize(shadingNormal + vec3(0.0, 1.0, 0.0));
            }

            // a wreck has no team colour; the army index 0 (props, units without an army) is white
            vec3 teamColour = vWreck > 0.5 ? vec3(0.5) : uArmyColours[vArmy];
            vec4 specular = texture(uSpecular, vUv);
            vec3 color;
            if (uShader == 0)
            {
                color = albedoTexel.rgb * lightOfDot(dot(uSunDirection, shadingNormal));
            }
            else if (uShader == 2)
            {
                color = shadeUef(albedoTexel, specular, shadingNormal, toCamera, uSunDirection, teamColour);
            }
            else if (uShader == 3)
            {
                color = shadeAeon(albedoTexel, specular, shadingNormal, toCamera, uSunDirection, teamColour);
            }
            else if (uShader == 4)
            {
                color = shadeCybran(albedoTexel, specular, shadingNormal, toCamera, uSunDirection, teamColour);
            }
            else if (uShader == 5)
            {
                color = shadeSeraphim(albedoTexel, specular, shadingNormal, toCamera, uSunDirection, teamColour);
            }
            else
            {
                color = shadeNormalMapped(albedoTexel, specular, shadingNormal, toCamera, uSunDirection);
            }
            color = clamp(color, 0.0, 1.0);
            color = mix(color, vec3(dot(color, vec3(0.3, 0.59, 0.11))) * vec3(0.5, 0.47, 0.45), vWreck);
            color = mix(color, uHighlight, vHighlight * 0.55);
            outColor = vec4(color, uGhostAlpha);
        }
        """;

    /// <summary>
    /// The model's pixel in the look the 3D view had before it shaded as the game does, for a card that cannot
    /// compile or link <see cref="ModelFragment"/> (<c>state.gpu.objects.shading</c> then says <c>fallback</c>):
    /// its albedo (cut out below the shader's alpha reference) lit as the terrain,
    /// from both sides (leaves and thin parts show their back; cut-out foliage with its normals
    /// leaning up, as a crown takes the light), and mixed with the highlight's
    /// colour when highlighted. A wreck is grey and darker, as the game's burnt wreckage.
    /// </summary>
    public static string ModelFragmentFallback(bool es) => TerrainShaders.Header(es) + TerrainShaders.Lighting + """
        in vec3 vNormal;
        in vec3 vTangent;
        in vec3 vBinormal;
        in vec3 vWorld;
        in vec2 vUv;
        in vec2 vUv1;
        in float vHighlight;
        in float vWreck;
        flat in int vArmy;
        out vec4 outColor;
        uniform sampler2D uAlbedo;
        // the normal map (unit 2; the game's x in green, y in alpha), the specular map (unit 3; specular
        // in rgb, the team colour's mask in alpha) and the cube map units reflect (unit 4); a model
        // without a map is given a flat normal, black specular and the gradient cube
        uniform sampler2D uNormals;
        uniform sampler2D uSpecular;
        uniform samplerCube uEnvironment;
        // the team colour by the army index of the instance (0 unused: white)
        uniform vec3 uArmyColours[18];
        // the map's specular colour (its lighting's) and the camera
        uniform vec4 uSpecularColor;
        uniform vec3 uEye;
        // the alpha below which a pixel is cut out; below 0 for none
        uniform float uAlphaTest;
        // 1 for foliage (the model has leaves), whose normals lean up; 0 for the rest
        uniform float uFoliage;
        uniform vec3 uHighlight;
        // the alpha the model is drawn with: 1, or less for the ghost of a unit to be placed (U-12)
        uniform float uGhostAlpha;
        // what the albedo is multiplied with: white for a model, the theme's colour for the box of a missing one
        uniform vec3 uColor;
        // how the game shades the level: the value of MeshPreview's PreviewShader (0 VertexNormal, 1
        // NormalMapped, 2 Uef, 3 Aeon, 4 Cybran, 5 Seraphim)
        uniform int uShader;

        void main()
        {
            vec4 albedo = texture(uAlbedo, vUv);
            if (uAlphaTest >= 0.0)
            {
                // the smaller mipmaps average a leaf texture's holes into alpha below the cut, which
                // would leave a tree seen from afar as its bare trunk: the cut reads the alpha from
                // the first or second level whatever the distance
                vec2 texel = vUv * vec2(textureSize(uAlbedo, 0));
                vec2 dx = dFdx(texel);
                vec2 dy = dFdy(texel);
                float level = 0.5 * log2(max(max(dot(dx, dx), dot(dy, dy)), 1e-8));
                if (textureLod(uAlbedo, vUv, clamp(level, 0.0, 1.0)).a < uAlphaTest)
                {
                    discard;
                }
            }
            vec3 normal = normalize(vNormal);
            if (!gl_FrontFacing)
            {
                normal = -normal;
            }
            if (uFoliage > 0.5)
            {
                // foliage: cards of leaves stand at every angle, and lit by their own normals most face
                // away from a high sun and show black; a crown takes the light as a whole, so its
                // normals lean half way up
                normal = normalize(normal + vec3(0.0, 1.0, 0.0));
            }
            vec3 base = albedo.rgb;
            if (uShader >= 2 && uShader <= 4)
            {
                base = min(base * 1.8, vec3(1.0));
            }
            else if (uShader == 5)
            {
                base = (albedo.bbg + vec3(0.4, 0.43, 0.47)) * 0.8;
            }
            vec3 color = lightOf(normal) * base * uColor;
            color = mix(color, vec3(dot(color, vec3(0.3, 0.59, 0.11))) * vec3(0.5, 0.47, 0.45), vWreck);
            color = mix(color, uHighlight, vHighlight * 0.55);
            outColor = vec4(color, uGhostAlpha);
        }
        """;

    /// <summary>
    /// A marker's symbol, drawn once per marker: an upright diamond whose lower tip stands on the
    /// marker's place. Each instance is its place, its size close by and its colour (the fourth
    /// value: highlighted, 0 or 1). From <see cref="ObjectPlacement.MarkerNear"/> on it grows with
    /// the distance to the eye, so that it keeps its size on screen
    /// (<see cref="ObjectPlacement.MarkerHeight"/>, which picking uses).
    /// </summary>
    public static string MarkerVertex(bool es) => TerrainShaders.Header(es) + """
        layout(location = 0) in vec3 aPosition;
        layout(location = 1) in vec3 aNormal;
        layout(location = 3) in vec4 iPlace;
        layout(location = 4) in vec4 iColor;
        uniform mat4 uViewProjection;
        uniform vec3 uEye;
        uniform float uNear;
        out vec3 vNormal;
        out vec3 vColor;
        out float vHighlight;

        void main()
        {
            float height = iPlace.w * max(1.0, distance(iPlace.xyz, uEye) / uNear);
            vec3 world = iPlace.xyz + aPosition * height;
            vNormal = aNormal;
            vColor = iColor.rgb;
            vHighlight = iColor.a;
            gl_Position = uViewProjection * vec4(world, 1.0);
        }
        """;

    /// <summary>
    /// A marker's pixel: its kind's colour, shaded by the sun enough to show the diamond's facets,
    /// and lighter with the highlight's colour when highlighted.
    /// </summary>
    public static string MarkerFragment(bool es) => TerrainShaders.Header(es) + """
        in vec3 vNormal;
        in vec3 vColor;
        in float vHighlight;
        out vec4 outColor;
        uniform vec3 uSunDirection;
        uniform vec3 uHighlight;

        void main()
        {
            float light = 0.55 + 0.45 * max(dot(normalize(vNormal), uSunDirection), 0.0);
            vec3 color = vColor * light;
            color = mix(color, uHighlight, vHighlight * 0.6);
            outColor = vec4(color, 1.0);
        }
        """;
}
