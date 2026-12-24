namespace Stratezone.Presentation.World3D;

// Compiled together at runtime so builds without ray tracing never import an unsupported shader stage.
internal static class TerrainRayShaders
{
    private const string Ray = """
        #version 460
        #extension GL_EXT_ray_tracing : require

        """;

    private const string Frame = """
        layout(set=0, binding=5, std140) uniform Frame {
            vec4 right;  // xyz are camera axes. w holds half width, half height and depth range.
            vec4 up;
            vec4 back;
            vec4 eye;    // w is signed far-plane Z.
            vec4 sun;
            vec4 sunlight;
        };
        layout(set=0, binding=0) uniform sampler2D depths;
        layout(set=0, binding=1) uniform sampler2D normals;
        layout(set=0, binding=2, std430) buffer Irradiance { uint samples[]; };

        """;

    internal const string Generate = Ray + Frame + """
        layout(set=0, binding=3) uniform accelerationStructureEXT scene;
        layout(location=0) rayPayloadEXT vec4 bounce;

        void main() {
            ivec2 pixel = ivec2(gl_LaunchIDEXT.xy);
            uint index = gl_LaunchIDEXT.y * gl_LaunchSizeEXT.x + gl_LaunchIDEXT.x;
            float depth = texelFetch(depths, pixel, 0).r;
            if (depth == 0.) { samples[index] = 0u; return; }

            // Forward+ uses reversed depth. In this orthographic camera all three axes are linear.
            vec2 ndc = (vec2(pixel) + .5) * 2. / vec2(gl_LaunchSizeEXT.xy) - 1.;
            mat3 camera = mat3(right.xyz, up.xyz, back.xyz);
            vec3 p = eye.xyz + camera * vec3(ndc.x * right.w, ndc.y * up.w, depth * back.w + eye.w);
            vec3 normal = normalize(camera * (texelFetch(normals, pixel, 0).xyz * 2. - 1.));
            vec3 tangent = normalize(cross(normal, abs(normal.y) < .95 ? vec3(0,1,0) : vec3(1,0,0)));
            vec3 bitangent = cross(normal, tangent);
            vec3 start = p + normal * .022;

            // Interleave cosine-weighted strata. No history to smear on a rapid pan or a broken bridge.
            float phase = fract(52.982 * fract(dot(vec2(pixel), vec2(.06711056, .00583715))));
            float jitter = fract(52.982 * fract(dot(vec2(pixel.yx), vec2(.06711056, .00583715))));
            const int rays = 8;
            vec4 light = vec4(0);
            for (int i = 0; i < rays; i++) {
                float angle = 6.2831853 * (phase + float(i) * .618034);
                float r2 = (float(i) + jitter) / float(rays);
                vec3 dir = normal * sqrt(1. - r2) + sqrt(r2) * (tangent * cos(angle) + bitangent * sin(angle));
                // Send the incident direction in the payload. The hit returns reflectance times cosine and distance.
                bounce = sun;
                traceRayEXT(scene, gl_RayFlagsOpaqueEXT, 255, 0, 0, 0, start, .015, dir, 8., 0);
                if (bounce.a <= 0.) continue;
                float weight = 1. - smoothstep(.15, 8., bounce.a);
                light.a += weight;
                if (any(greaterThan(bounce.rgb, vec3(0)))) {
                    // A shadow ray from the hit towards the sun decides if the bounce is lit.
                    vec3 reflected = bounce.rgb;
                    vec3 at = start + dir * (bounce.a - .009);
                    // An occluder leaves the positive distance intact. A miss clears the payload.
                    traceRayEXT(scene, gl_RayFlagsOpaqueEXT | gl_RayFlagsTerminateOnFirstHitEXT | gl_RayFlagsSkipClosestHitShaderEXT,
                        255, 0, 0, 0, at, .004, sun.xyz, 36., 0);
                    if (bounce.a <= 0.) light.rgb += weight * reflected;
                }
            }
            samples[index] = packUnorm4x8(light / float(rays));
        }
        """;

    internal const string Hit = Ray + """
        layout(set=0, binding=4, std430) readonly buffer Geometry { vec4 vertices[]; };
        layout(location=0) rayPayloadInEXT vec4 bounce;
        hitAttributeEXT vec2 uv;
        void main() {
            int offset = gl_InstanceCustomIndexEXT + gl_PrimitiveID * 3;
            vec4 a = vertices[offset], b = vertices[offset+1], c = vertices[offset+2];
            vec3 n = normalize(cross(b.xyz - a.xyz, c.xyz - a.xyz) * mat3(gl_WorldToObjectEXT));
            n = faceforward(n, gl_WorldRayDirectionEXT, n);
            vec3 color = unpackUnorm4x8(uint(a.w)).rgb * (1. - uv.x - uv.y)
                + unpackUnorm4x8(uint(b.w)).rgb * uv.x + unpackUnorm4x8(uint(c.w)).rgb * uv.y;
            bounce = vec4(color * max(dot(n, bounce.xyz), 0.), gl_HitTEXT);
        }
        """;

    internal const string Miss = Ray + """
        layout(location=0) rayPayloadInEXT vec4 bounce;
        void main() { bounce = vec4(0); }
        """;

    internal const string Resolve = "#version 450\n" + Frame + """
        layout(local_size_x=8, local_size_y=8) in;
        layout(rgba16f, set=0, binding=3) uniform image2D image;
        void main() {
            ivec2 p = ivec2(gl_GlobalInvocationID.xy);
            ivec2 size = imageSize(image);
            if (any(greaterThanEqual(p, size))) return;
            vec4 base = imageLoad(image, p);
            if (base.a < .99) return; // Preserve the lake and its wave mask.
            vec3 normal = texelFetch(normals, p, 0).xyz * 2. - 1.;
            float z = texelFetch(depths, p, 0).r;
            vec4 light = vec4(0);
            float sum = 0.;
            // Denoise in the same frame, respecting depth and normal discontinuities.
            for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) {
                ivec2 q = clamp(p + ivec2(x,y), ivec2(0), size-1);
                float dz = (texelFetch(depths, q, 0).r - z) * back.w;
                vec3 dn = texelFetch(normals, q, 0).xyz * 2. - 1. - normal;
                float w = exp2(-.17 * float(x*x+y*y) - 26. * dz*dz - 3. * dot(dn,dn));
                light += w * unpackUnorm4x8(samples[q.y * size.x + q.x]);
                sum += w;
            }
            light /= sum;
            // Preserve direct light on sun-facing surfaces. Use the lit color as a diffuse albedo estimate.
            float facing = max(0., dot(mat3(right.xyz, up.xyz, back.xyz) * normal, sun.xyz));
            vec3 gain = vec3(1. - light.a * (.82 - .36 * facing)) + light.rgb * sunlight.rgb;
            imageStore(image, p, vec4(base.rgb * gain, base.a));
        }
        """;
}
