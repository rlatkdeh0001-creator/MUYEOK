shader_type spatial;
render_mode unshaded, cull_disabled;

#include "res://map3d/regions.gdshaderinc"

uniform sampler2D biomes : filter_nearest, repeat_disable;
uniform vec2 origin_km;
uniform float density = 2.0;
uniform int map_style = 1;
varying vec3 terrain_point;

void vertex() {
	terrain_point = VERTEX;
}

// 팔레트는 sRGB. 색을 섞기 전에 지형 번호를 먼저 판독한다.
vec3 pigment(int k, int style) {
	if (k == 5) { return style == 2 ? vec3(0.22,0.56,0.65) : vec3(0.095,0.21,0.30); }
	if (k == 6) { return style == 2 ? vec3(0.08,0.25,0.36) : vec3(0.051,0.098,0.149); }
	if (k == 7) { return vec3(0.18,0.12,0.22); }
	if (style == 2) {
		if (k == 1) { return vec3(0.16,0.35,0.19); }
		if (k == 2) { return vec3(0.50,0.35,0.22); }
		if (k == 3) { return vec3(0.88,0.73,0.39); }
		if (k == 4) { return vec3(0.68,0.76,0.70); }
		return vec3(0.41,0.58,0.31);
	}
	if (k == 1) { return vec3(0.09,0.19,0.15); }
	if (k == 2) { return vec3(0.38,0.34,0.27); }
	if (k == 3) { return vec3(0.44,0.34,0.21); }
	if (k == 4) { return vec3(0.33,0.39,0.42); }
	return vec3(0.19,0.29,0.24);
}

// 단색 실선 대신 인쇄된 호 무늬를 엇갈리게 찍는다.
float arc_mark(vec2 p, float spacing) {
	vec2 cell = p / spacing;
	cell.x += 0.5 * mod(floor(cell.y), 2.0);
	vec2 q = fract(cell) - 0.5;
	float dist = abs(q.y - 0.8*q.x*q.x + 0.08);
	return (1.0-smoothstep(0.014, 0.068, dist)) * (1.0-smoothstep(0.22, 0.34, abs(q.x)));
}

void fragment() {
	vec2 km = terrain_point.xz - origin_km;
	vec2 dims = vec2(textureSize(biomes, 0));
	vec2 uv = (km * density + 0.5) / dims;
	vec3 field = texture(biomes, uv).rgb;
	int k = int(round(field.r * 255.0));
	vec3 color = pigment(k, map_style);
	// 지형 번호 자체를 선형 보간하면 중간 번호의 엉뚱한 지형이 끼어든다.
	// 인접한 표본도 각각 팔레트에서 찾은 뒤 색만 섞는다.
	vec2 step_uv = min(fwidth(uv) * 0.42, vec2(1.25) / dims);
	vec2 dx = vec2(step_uv.x, 0.0);
	vec2 dz = vec2(0.0, step_uv.y);
	vec3 around = pigment(int(round(texture(biomes, uv-dx).r * 255.0)), map_style)
		+ pigment(int(round(texture(biomes, uv+dx).r * 255.0)), map_style)
		+ pigment(int(round(texture(biomes, uv-dz).r * 255.0)), map_style)
		+ pigment(int(round(texture(biomes, uv+dz).r * 255.0)), map_style);
	color = mix(color, around * 0.25, 0.55);
	vec3 n = normalize(cross(dFdx(terrain_point), dFdy(terrain_point)));
	n *= sign(n.y);
	float shade = dot(n, normalize(vec3(-0.60, 0.82, -0.45)));
	float grain = fract(52.982 * fract(dot(floor(FRAGCOORD.xy), vec2(0.06711, 0.00584)))) - 0.5;
	vec3 paper = vec3(0.90, 0.84, 0.68);
	if (k == 5 || k == 6) {
		float coast = 1.0-smoothstep(0.48, 0.97, field.b);
		float rings = smoothstep(0.80, 0.99, cos(49.0 * (field.b - 0.5)));
		color = mix(color, vec3(0.58,0.73,0.79), coast * (0.10 + 0.42 * rings));
		float fade = smoothstep(0.0, 30.0, min(min(km.x, km.y), min(dims.x/density-km.x, dims.y/density-km.y)));
		color += (arc_mark(km, 17.0) * 0.052 + grain * 0.012) * fade;
	} else {
		if (map_style == 3) { color = mix(color, paper, 0.62); }
		if (show_regions) { color = overlay_regions(color, uv, map_style); }
		color *= 0.70 + shade * 0.35 + field.g * 0.24;
		if (map_style == 1) {
			float mark = 0.0;
			if (k == 3) { mark = arc_mark(km + vec2(field.g*3.0,0.0), 11.0) * 0.38; }
			if (k == 2 || k == 7) { mark = smoothstep(0.76,0.99,sin(2.6*km.x + 3.4*km.y)) * 0.14; }
			if (k == 4) {
				vec2 tuft = fract(km/9.0) - 0.5;
				mark = (1.0 - smoothstep(0.015,0.065,abs(abs(tuft.x) + 0.4*tuft.y - 0.06))) * (1.0-step(0.15,abs(tuft.y))) * 0.23;
			}
			color = mix(color, paper, mark + 0.037) + grain * 0.026;
		}
		color = mix(color, paper, 0.55 * smoothstep(0.41, 0.49, field.b));
	}
	color = clamp(color, 0.0, 1.0);
	ALBEDO = OUTPUT_IS_SRGB ? color : pow(color, vec3(2.2));
}
