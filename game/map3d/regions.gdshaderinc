// 독립된 덮개: R 나라, G 도시 관할, B 선 강도. 물과 지형 원본은 바꾸지 않는다.
uniform sampler2D borders : filter_nearest, repeat_disable;
uniform sampler2D country_colors : filter_nearest, repeat_disable;
uniform sampler2D political_colors : filter_nearest, repeat_disable;
uniform bool show_regions = true;
uniform bool diplomacy = false;
uniform sampler2D relations : filter_nearest, repeat_disable;

vec3 overlay_regions(vec3 land, vec2 uv, int style) {
	vec3 region = texture(borders, uv).rgb;
	if (diplomacy) {
		// Palette channels: red = enemy, green = selected (outline only), blue = ally.
		vec3 relation = texture(relations, vec2((round(region.r * 255.0) + 0.5) / 256.0, 0.5)).rgb;
		if (relation.r > 0.5) { land = mix(land, vec3(0.94, 0.12, 0.12), 0.84); }
		if (relation.b > 0.5) { land = mix(land, vec3(0.12, 0.38, 0.96), 0.84); }
		if (region.b > 0.9 && relation.g > 0.5) { return vec3(1.0, 0.85, 0.32); }
	}
	if (style == 2) {
		// 자연색 위에는 굵은 국경 마스크 중 나라 ID가 바뀌는 한 표본만 그린다.
		// 바닷가와 관할선은 제외하고, 지형에 나라색을 섞지 않는다.
		if (region.b < 0.9) { return land; }
		vec2 texel = 1.0 / vec2(textureSize(borders, 0));
		float west = texture(borders, uv - vec2(texel.x, 0.0)).r;
		float north = texture(borders, uv - vec2(0.0, texel.y)).r;
		if (region.r == west && region.r == north) { return land; }
		return mix(land, vec3(0.96, 0.90, 0.71), 0.42);
	}
	vec2 lookup = vec2((round(region.r * 255.0) + 0.5) / 256.0, 0.5);
	vec3 ink = style == 3 ? texture(political_colors, lookup).rgb : texture(country_colors, lookup).rgb;
	// G는 관할 ID다. 구역마다 다른 잉크를 섞지 않고 B의 가는 선으로만 구별한다.
	land = mix(land, ink, style == 3 ? 0.95 : 0.43);
	vec3 line = vec3(0.96, 0.82, 0.54);
	// 흰 땅 위에는 밝은 금색 대신 짙은 금갈색 선을 쓴다.
	if (style == 3 && min(ink.r, min(ink.g, ink.b)) > 0.85) { line = vec3(0.40, 0.29, 0.15); }
	return mix(land, line, region.b * (style == 3 ? 0.98 : 0.69));
}
