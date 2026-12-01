// A realistic person with its clothing and its skin recoloured: the mask of the character (red on
// the clothing, green on the bare skin, made by tools/rig_person.py) says where, and each texel
// keeps its light and shade (its luminance against the mean colour of its kind in the original).
shader_type spatial;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D mr_tex : hint_default_white, filter_linear_mipmap, repeat_disable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_disable;
uniform sampler2D mask_tex : hint_default_black, filter_linear_mipmap, repeat_disable;
uniform bool has_mr = false;
uniform bool has_normal = false;
uniform float metallic_factor = 1.0;
uniform float roughness_factor = 1.0;
uniform vec3 cloth_base : source_color = vec3(0.885, 0.316, 0.047);
uniform vec3 cloth_to : source_color = vec3(0.885, 0.316, 0.047);
uniform vec3 skin_base : source_color = vec3(0.72, 0.56, 0.5);
uniform vec3 skin_to : source_color = vec3(0.72, 0.56, 0.5);

const vec3 LUMA = vec3(0.2126, 0.7152, 0.0722);

void fragment() {
	vec3 c = texture(albedo_tex, UV).rgb;
	vec2 m = texture(mask_tex, UV).rg;
	float l = dot(c, LUMA);
	vec3 cloth = cloth_to * (l / max(dot(cloth_base, LUMA), 0.002));
	vec3 skin = skin_to * (l / max(dot(skin_base, LUMA), 0.002));
	c = mix(c, min(cloth, vec3(1.0)), m.r);
	c = mix(c, min(skin, vec3(1.0)), m.g);
	ALBEDO = c;
	if (has_mr) {
		vec4 mr = texture(mr_tex, UV);
		ROUGHNESS = mr.g * roughness_factor;
		METALLIC = mr.b * metallic_factor;
	} else {
		ROUGHNESS = 0.8;
		METALLIC = 0.0;
	}
	if (has_normal) {
		NORMAL_MAP = texture(normal_tex, UV).rgb;
	}
}
