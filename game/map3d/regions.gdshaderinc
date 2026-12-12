// 독립된 덮개: R 나라, G 도시 관할, B 선 강도. 물과 지형 원본은 바꾸지 않는다.
uniform sampler2D borders : filter_nearest, repeat_disable;
uniform sampler2D country_colors : filter_nearest, repeat_disable;
uniform bool show_regions = true;

vec3 overlay_regions(vec3 land, vec2 uv, int style) {
	vec3 region = texture(borders, uv).rgb;
	vec3 ink = texture(country_colors, vec2((round(region.r * 255.0) + 0.5) / 256.0, 0.5)).rgb;
	float area = round(region.g * 255.0);
	vec3 tint = 0.5 + 0.5 * cos(area * 2.39996 + vec3(0.0, 2.1, 4.2));
	float weight = style == 3 ? 0.82 : (style == 2 ? 0.06 : 0.43);
	if (style == 3) {
		ink = clamp(ink * 1.7 + 0.03, 0.0, 1.0);
	}
	if (area > 0.0) {
		ink = mix(ink, tint, style == 3 ? 0.24 : 0.10);
	}
	land = mix(land, ink, weight);
	vec3 line = style == 2 ? vec3(0.96, 0.90, 0.71) : vec3(0.96, 0.82, 0.54);
	return mix(land, line, region.b * (style == 3 ? 0.98 : (style == 2 ? 0.42 : 0.69)));
}
