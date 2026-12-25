shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_disabled;

// 2.5D HD-2D crisp hi-bit pixel sprite shader supporting Y-billboard or spherical billboarding,
// alpha scissor cutout, hit flash, tint modulation, and Dragon Strain / elemental aura glow.

uniform sampler2D albedo_texture : source_color, filter_nearest, repeat_disable;
uniform int billboard_mode : hint_enum("Y_Billboard:0,Spherical:1,Disabled:2") = 0;
uniform float alpha_scissor_threshold : hint_range(0.0, 1.0) = 0.5;
uniform vec4 tint_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 flash_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 aura_color : source_color = vec4(0.22, 0.83, 0.91, 1.0);
uniform float aura_strength : hint_range(0.0, 3.0) = 0.0;
uniform float aura_pulse_speed : hint_range(0.0, 12.0) = 3.5;
uniform float strain_ratio : hint_range(0.0, 1.0) = 0.0;
uniform float emission_boost : hint_range(0.0, 2.0) = 0.22;
uniform bool flip_h = false;

void vertex() {
	vec3 scale_xyz = vec3(
		length(MODEL_MATRIX[0].xyz),
		length(MODEL_MATRIX[1].xyz),
		length(MODEL_MATRIX[2].xyz)
	);

	if (billboard_mode == 1) {
		// Spherical billboard facing camera directly while preserving node scale.
		mat4 bb = mat4(
			vec4(INV_VIEW_MATRIX[0].xyz * scale_xyz.x, 0.0),
			vec4(INV_VIEW_MATRIX[1].xyz * scale_xyz.y, 0.0),
			vec4(INV_VIEW_MATRIX[2].xyz * scale_xyz.z, 0.0),
			MODEL_MATRIX[3]
		);
		MODELVIEW_MATRIX = VIEW_MATRIX * bb;
		MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
	} else if (billboard_mode == 0) {
		// Y-axis locked billboard (classic HD-2D upright sprite orientation).
		vec3 flat_fwd = vec3(INV_VIEW_MATRIX[2].x, 0.0, INV_VIEW_MATRIX[2].z);
		float fwd_len = length(flat_fwd);
		vec3 cam_forward = fwd_len > 0.0001 ? (flat_fwd / fwd_len) : vec3(0.0, 0.0, 1.0);
		vec3 up_vec = vec3(0.0, 1.0, 0.0);
		vec3 right_vec = normalize(cross(up_vec, cam_forward));
		mat4 ybb = mat4(
			vec4(right_vec * scale_xyz.x, 0.0),
			vec4(up_vec * scale_xyz.y, 0.0),
			vec4(cam_forward * scale_xyz.z, 0.0),
			MODEL_MATRIX[3]
		);
		MODELVIEW_MATRIX = VIEW_MATRIX * ybb;
		MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
	}
}

void fragment() {
	vec2 uv = flip_h ? vec2(1.0 - UV.x, UV.y) : UV;
	vec4 tex = texture(albedo_texture, uv);

	float pulse = 0.72 + 0.28 * sin(TIME * aura_pulse_speed);
	float effective_aura = max(aura_strength, strain_ratio * 1.35) * pulse;

	// Sample 4-connected texel neighbors to build crisp 1px hi-bit outer aura halo & inner rim.
	vec2 texel = 1.0 / max(vec2(textureSize(albedo_texture, 0)), vec2(1.0));
	float a_up = texture(albedo_texture, clamp(uv + vec2(0.0, -texel.y), vec2(0.0), vec2(1.0))).a;
	float a_dn = texture(albedo_texture, clamp(uv + vec2(0.0, texel.y), vec2(0.0), vec2(1.0))).a;
	float a_lt = texture(albedo_texture, clamp(uv + vec2(-texel.x, 0.0), vec2(0.0), vec2(1.0))).a;
	float a_rt = texture(albedo_texture, clamp(uv + vec2(texel.x, 0.0), vec2(0.0), vec2(1.0))).a;
	float neighbor_max = max(max(a_up, a_dn), max(a_lt, a_rt));
	float neighbor_min = min(min(a_up, a_dn), min(a_lt, a_rt));

	bool is_opaque_pixel = tex.a >= alpha_scissor_threshold;
	bool is_outer_aura = (!is_opaque_pixel) && (effective_aura > 0.05) && (neighbor_max >= alpha_scissor_threshold);
	bool is_inner_rim = is_opaque_pixel && (neighbor_min < alpha_scissor_threshold);

	if (is_outer_aura) {
		ALBEDO = aura_color.rgb;
		EMISSION = aura_color.rgb * (0.85 + effective_aura * 0.75);
		ALPHA = 1.0;
		ALPHA_SCISSOR_THRESHOLD = alpha_scissor_threshold;
	} else {
		vec3 base_rgb = tex.rgb * tint_color.rgb;
		vec3 flashed_rgb = mix(base_rgb, flash_color.rgb, flash_amount);
		vec3 rim_glow = is_inner_rim ? (aura_color.rgb * effective_aura * 0.65) : vec3(0.0);
		vec3 strain_glow = aura_color.rgb * (strain_ratio * 0.25 * pulse);

		ALBEDO = flashed_rgb;
		EMISSION = (flashed_rgb * emission_boost) + (flash_color.rgb * flash_amount * 0.85) + rim_glow + strain_glow;
		ALPHA = tex.a * tint_color.a;
		ALPHA_SCISSOR_THRESHOLD = alpha_scissor_threshold;
	}
}
