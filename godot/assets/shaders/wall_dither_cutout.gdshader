shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// Foreground-wall screen-space 4x4 Bayer dither cutout shader for isometric 2.5D exploration.
// Cuts away only fragments situated along the sightline BETWEEN the camera and player_world_pos.

uniform vec4 albedo_color : source_color = vec4(0.62, 0.56, 0.48, 1.0);
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform bool use_texture = false;
uniform float roughness : hint_range(0.0, 1.0) = 0.85;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;

uniform vec3 player_world_pos = vec3(0.0, 0.0, 0.0);
uniform float player_height_offset : hint_range(0.0, 3.0) = 0.9;
uniform float cutout_radius : hint_range(0.25, 8.0) = 2.6;
uniform float cutout_softness : hint_range(0.1, 4.0) = 1.1;
uniform float min_opacity : hint_range(0.0, 1.0) = 0.12;
uniform bool cutout_enabled = true;

varying vec3 v_world_pos;

float bayer4x4(ivec2 pixel_coord) {
	int x = pixel_coord.x & 3;
	int y = pixel_coord.y & 3;
	int idx = y * 4 + x;
	const float m[16] = float[16](
		 0.0,  8.0,  2.0, 10.0,
		12.0,  4.0, 14.0,  6.0,
		 3.0, 11.0,  1.0,  9.0,
		15.0,  7.0, 13.0,  5.0
	);
	return (m[idx] + 0.5) / 16.0;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	if (cutout_enabled) {
		vec3 cam_pos = CAMERA_POSITION_WORLD;
		vec3 target_pos = player_world_pos + vec3(0.0, player_height_offset, 0.0);
		vec3 seg = target_pos - cam_pos;
		float seg_len_sq = dot(seg, seg);
		float seg_len = sqrt(max(seg_len_sq, 0.0001));
		vec3 seg_dir = seg / seg_len;

		vec3 to_frag = v_world_pos - cam_pos;
		float dist_along = dot(to_frag, seg_dir);

		// Only dither geometry strictly between the camera and the player target.
		if (dist_along > 0.25 && dist_along < seg_len - 0.35) {
			float t = clamp(dist_along / seg_len, 0.0, 1.0);
			vec3 closest_pt = cam_pos + seg * t;
			float perp_dist = length(v_world_pos - closest_pt);

			float outer_radius = max(cutout_radius, 0.05);
			float inner_radius = clamp(outer_radius - max(cutout_softness, 0.001), 0.01, outer_radius - 0.001);
			float radial = smoothstep(inner_radius, outer_radius, perp_dist);
			float depth_fade = 1.0 - smoothstep(seg_len - 0.85, seg_len - 0.20, dist_along);
			float opacity = mix(1.0, mix(min_opacity, 1.0, radial), depth_fade);

			float dither_threshold = bayer4x4(ivec2(FRAGCOORD.xy));
			if (opacity < dither_threshold) {
				discard;
			}
		}
	}

	vec4 base = use_texture ? (texture(albedo_texture, UV) * albedo_color) : albedo_color;
	ALBEDO = base.rgb;
	ROUGHNESS = roughness;
	METALLIC = metallic;
}
