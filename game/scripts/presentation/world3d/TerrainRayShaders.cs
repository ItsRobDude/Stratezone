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
            vec4 sun;      // w selects terrain (0), models (1) or the reflected camera (2).
            vec4 sunlight; // w is lake height.
            vec4 scroll;   // xy wrap the static grid. zw locate the pixel in the previous view.
        };
        layout(set=0, binding=0) uniform sampler2D depths;
        layout(set=0, binding=1) uniform sampler2D normals;
        layout(set=0, binding=2, std430) buffer Irradiance { uint samples[]; };

        """;

    private const string Queue = """
        layout(set=0, binding=9, std430) buffer Work { uint count; uint pixels[]; };

        // Wrapping is one-to-one. Each terrain pixel owns exactly one slot in this view.
        uvec2 grid(uvec2 pixel, uvec2 size) { return (pixel + uvec2(scroll.xy)) % size; }
        uint address(uvec2 slot, uvec2 size) { return size.x * size.y + 3u * (slot.y * size.x + slot.x); }

        """;

    // Group newly exposed terrain pixels before tracing. A single leaf need not send
    // an otherwise empty group through the whole ray shader. Models have denser coverage.
    internal const string Gather = "#version 450\n" + Frame + Queue + """
        layout(local_size_x=8, local_size_y=8) in;
        layout(rgba16f, set=0, binding=3) uniform readonly image2D image;
        shared uint used;
        shared uint first;

        bool needsLight(ivec2 pixel, uvec2 size) {
            if (any(greaterThanEqual(uvec2(pixel), size))) return false;
            uint index = uint(pixel.y) * size.x + uint(pixel.x);
            uint cache = address(grid(uvec2(pixel), size), size);
            float depth = texelFetch(depths, pixel, 0).r;
            if (depth == 0. || imageLoad(image, pixel).a < .99) {
                samples[index] = 0u;
                samples[cache+2] = 0u;
                return false;
            }

            // Compare against the original surface, never against an accumulated screen color.
            ivec2 old = pixel + ivec2(scroll.zw);
            vec3 normal = texelFetch(normals, pixel, 0).xyz;
            float along = dot(eye.xyz, back.xyz) + (depth * back.w + eye.w);
            float tolerance = 2.5 * abs(right.w) / float(size.x);
            if (all(lessThan(uvec2(old), size))) {
                vec4 previous = unpackUnorm4x8(samples[cache+2]);
                float dz = along - uintBitsToFloat(samples[cache+1]);
                vec3 dn = previous.xyz - normal;
                if (previous.w > 0. && abs(dz) < tolerance && dot(dn,dn) < .0025) {
                    samples[index] = samples[cache];
                    return false;
                }
            }
            samples[cache+1] = floatBitsToUint(along);
            samples[cache+2] = packUnorm4x8(vec4(normal, 1.));
            return true;
        }

        void main() {
            if (gl_LocalInvocationIndex == 0u) used = 0u;
            barrier();
            uvec2 p = gl_GlobalInvocationID.xy;
            bool trace = needsLight(ivec2(p), uvec2(imageSize(image)));
            uint lane = trace ? atomicAdd(used, 1u) : 0u;
            barrier();
            if (gl_LocalInvocationIndex == 0u && used > 0u) first = atomicAdd(count, used);
            barrier();
            if (trace) pixels[first+lane] = p.x | (p.y << 16);
        }
        """;

    internal const string Generate = Ray + Frame + Queue + """
        layout(set=0, binding=3) uniform accelerationStructureEXT terrain;
        layout(set=0, binding=8) uniform accelerationStructureEXT actors;
        layout(rgba16f, set=0, binding=7) uniform image2D target;
        layout(location=0) rayPayloadEXT vec4 bounce;

        // The second query only needs to search the segment in front of the nearest terrain hit.
        // Cached terrain lighting (pass 0) is independent of the moving models.
        void closest(vec3 start, float minimum, vec3 dir, float limit, bool specular) {
            vec4 incident = vec4(sun.xyz, specular ? -1. : 0.);
            bounce = incident;
            traceRayEXT(terrain, gl_RayFlagsOpaqueEXT, 1, 0, 0, 0, start, minimum, dir, limit, 0);
            if (sun.w == 0.) return;
            vec4 land = bounce;
            bounce = incident;
            traceRayEXT(actors, gl_RayFlagsOpaqueEXT, 6, 0, 0, 0, start, minimum, dir,
                land.a > 0. ? land.a : limit, 0);
            if (bounce.a <= 0.) bounce = land;
        }

        bool sunlit(vec3 at) {
            const uint flags = gl_RayFlagsOpaqueEXT | gl_RayFlagsTerminateOnFirstHitEXT | gl_RayFlagsSkipClosestHitShaderEXT;
            // An occluder leaves the positive distance intact. A miss clears the payload.
            traceRayEXT(terrain, flags, 1, 0, 0, 0, at, .004, sun.xyz, 36., 0);
            if (bounce.a > 0.) return false;
            if (sun.w == 0.) return true;
            bounce.a = 1.;
            traceRayEXT(actors, flags, 6, 0, 0, 0, at, .004, sun.xyz, 36., 0);
            return bounce.a <= 0.;
        }

        // One specular ray at half resolution on the lake. Also used for a restrained response
        // on hard surfaces. The hit shader returns linear paint lit by the sun and sky.
        vec4 reflection(vec3 start, vec3 dir) {
            closest(start, .035, dir, 42., true);
            return bounce.a > 0. ? vec4(bounce.rgb, 1.) : vec4(0.);
        }

        void main() {
            uvec2 size = uvec2(imageSize(target));
            bool lakePass = sun.w == 2.;
            ivec2 pixel = ivec2(gl_LaunchIDEXT.xy);
            if (sun.w == 0.) {
                // Keep neighboring rays in the same 8x8 block for coherent scene traversal.
                uvec2 p = gl_LaunchIDEXT.xy;
                uint task = (p.y >> 3) * gl_LaunchSizeEXT.x * 8u + (p.x >> 3) * 64u
                          + (p.y & 7u) * 8u + (p.x & 7u);
                if (task >= count) return;
                uint xy = pixels[task];
                pixel = ivec2(xy & 65535u, xy >> 16);
            }
            vec2 ndc = (vec2(pixel) + .5) * 2. / vec2(size) - 1.;
            mat3 camera = mat3(right.xyz, up.xyz, back.xyz);
            vec3 origin = eye.xyz + camera * vec3(ndc.x * right.w, ndc.y * up.w, 0.);
            if (lakePass) {
                vec3 dir = -back.xyz;
                vec3 lake = origin + dir * ((sunlight.w - origin.y) / dir.y);
                imageStore(target, pixel, reflection(lake, dir));
                return;
            }
            bool models = sun.w == 1.;
            uint index = uint(pixel.y) * size.x + uint(pixel.x);
            uvec2 slot = grid(uvec2(pixel), size);
            uint cache = address(slot, size);
            float depth = texelFetch(depths, pixel, 0).r;
            if (models && (depth == 0. || imageLoad(target, pixel).a < .99)) {
                samples[index] = 0u;
                return;
            }
            // Forward+ uses reversed depth. In this orthographic camera all three axes are linear.
            vec3 p = origin + back.xyz * (depth * back.w + eye.w);
            vec4 surface = texelFetch(normals, pixel, 0);
            vec3 normal = normalize(camera * (surface.xyz * 2. - 1.));
            vec3 tangent = normalize(cross(normal, abs(normal.y) < .95 ? vec3(0,1,0) : vec3(1,0,0)));
            vec3 bitangent = cross(normal, tangent);
            vec3 start = p + normal * .022;

            // Anchor the strata to the grid. Only raw incident light is reused, never filtered color.
            vec2 seed = models ? vec2(pixel) : vec2(slot);
            float phase = fract(52.982 * fract(dot(seed, vec2(.06711056, .00583715))));
            float jitter = fract(52.982 * fract(dot(seed.yx, vec2(.06711056, .00583715))));
            // The cached pass sees scenery alone. Moving geometry cannot bake a stale silhouette
            // into the ground. Model receivers see nearby structures, vehicles and other troops.
            int rays = models ? 2 : 3;
            vec4 light = vec4(0);
            for (int i = 0; i < rays; i++) {
                float angle = 6.2831853 * (phase + float(i) * .618034);
                float r2 = (float(i) + jitter) / float(rays);
                vec3 dir = normal * sqrt(1. - r2) + sqrt(r2) * (tangent * cos(angle) + bitangent * sin(angle));
                // Send the incident direction in the payload. The hit returns reflectance times cosine and distance.
                closest(start, models ? .08 : .015, dir, 8., false);
                if (bounce.a <= 0.) continue;
                float weight = 1. - smoothstep(.15, 8., bounce.a);
                light.a += weight;
                if (any(greaterThan(bounce.rgb, vec3(0)))) {
                    // A shadow ray from the hit towards the sun decides if the bounce is lit.
                    vec3 reflected = bounce.rgb;
                    vec3 at = start + dir * (bounce.a - .009);
                    if (sunlit(at)) light.rgb += weight * reflected;
                }
            }
            light /= float(rays);
            if (models) {
                vec3 dir = reflect(-back.xyz, normal);
                vec4 spec = reflection(start, dir);
                vec3 sky = vec3(.23,.33,.47) * max(dir.y, 0.);
                float fresnel = pow(1. - clamp(dot(normal, back.xyz), 0., 1.), 3.);
                light.rgb += mix(sky, spec.rgb, spec.a) * (.14 + .36 * fresnel);
            }
            samples[index] = packUnorm4x8(light);
            if (!models) samples[cache] = samples[index];
        }
        """;

    internal const string Hit = Ray + """
        layout(set=0, binding=4, std430) readonly buffer Geometry { vec4 vertices[]; };
        layout(set=0, binding=6, std430) readonly buffer Models { vec4 models[]; };
        layout(location=0) rayPayloadInEXT vec4 bounce;
        hitAttributeEXT vec2 uv;
        void main() {
            int id = gl_InstanceCustomIndexEXT;
            int offset = (id & 0x3fffff) + gl_PrimitiveID * 3;
            bool actor = (id & 0x800000) != 0;
            vec4 a = actor ? models[offset] : vertices[offset];
            vec4 b = actor ? models[offset+1] : vertices[offset+1];
            vec4 c = actor ? models[offset+2] : vertices[offset+2];
            vec3 n = normalize(cross(b.xyz - a.xyz, c.xyz - a.xyz) * mat3(gl_WorldToObjectEXT));
            n = faceforward(n, gl_WorldRayDirectionEXT, n);
            vec3 color = unpackUnorm4x8(uint(a.w)).rgb * (1. - uv.x - uv.y)
                + unpackUnorm4x8(uint(b.w)).rgb * uv.x + unpackUnorm4x8(uint(c.w)).rgb * uv.y;
            if ((id & 0x400000) != 0) color *= vec3(1., .56, .46);
            float direct = max(dot(n, bounce.xyz), 0.);
            vec3 illumination = bounce.w < 0. ? vec3(.42,.50,.63) + vec3(1.6,1.34,1.05)*direct : vec3(direct);
            bounce = vec4(color * illumination, gl_HitTEXT);
        }
        """;

    internal const string Miss = Ray + """
        layout(location=0) rayPayloadInEXT vec4 bounce;
        void main() { bounce = vec4(0); }
        """;

    internal const string Resolve = "#version 450\n" + Frame + """
        layout(local_size_x=8, local_size_y=8) in;
        layout(rgba16f, set=0, binding=3) uniform image2D image;
        // The 64 terrain pixels share a two-pixel border. Load each of the 144
        // surface samples once instead of reading 25 neighbors independently per pixel.
        shared vec4 geometry[144];
        shared uint lighting[144];
        vec4 surfaceAt(ivec2 p) {
            return vec4(texelFetch(normals, p, 0).xyz * 2. - 1., texelFetch(depths, p, 0).r);
        }
        void main() {
            ivec2 p = ivec2(gl_GlobalInvocationID.xy);
            ivec2 size = imageSize(image);
            bool terrain = sun.w == 0.;
            if (terrain) {
                for (int i = int(gl_LocalInvocationIndex); i < 144; i += 64) {
                    ivec2 q = clamp(ivec2(gl_WorkGroupID.xy) * 8 + ivec2(i%12,i/12) - 2, ivec2(0), size-1);
                    geometry[i] = surfaceAt(q);
                    lighting[i] = samples[q.y * size.x + q.x];
                }
                barrier();
            }
            if (any(greaterThanEqual(p, size))) return;
            vec4 base = imageLoad(image, p);
            if (base.a < .99) return; // Preserve the lake and its wave mask.
            int middle = int(gl_LocalInvocationID.y) * 12 + int(gl_LocalInvocationID.x) + 26;
            vec4 center = terrain ? geometry[middle] : surfaceAt(p);
            vec3 normal = center.xyz;
            vec4 light = vec4(0);
            float sum = 0.;
            // Denoise in the same frame, respecting depth and normal discontinuities.
            for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) {
                ivec2 q = clamp(p + ivec2(x,y), ivec2(0), size-1);
                int neighbor = middle + y * 12 + x;
                vec4 surface = terrain ? geometry[neighbor] : surfaceAt(q);
                float dz = (surface.w - center.w) * back.w;
                vec3 dn = surface.xyz - normal;
                float w = exp2(-.17 * float(x*x+y*y) - 26. * dz*dz - 3. * dot(dn,dn));
                light += w * unpackUnorm4x8(terrain ? lighting[neighbor] : samples[q.y * size.x + q.x]);
                sum += w;
            }
            light /= sum;
            // Preserve direct light on sun-facing surfaces. Use the lit color as a diffuse albedo estimate.
            float facing = max(0., dot(mat3(right.xyz, up.xyz, back.xyz) * normal, sun.xyz));
            float occlusion = sun.w == 1. ? .44 - .2 * facing : .73 - .31 * facing;
            vec3 gain = vec3(1. - light.a * occlusion) + light.rgb * sunlight.rgb;
            imageStore(image, p, vec4(base.rgb * gain, base.a));
        }
        """;
}
