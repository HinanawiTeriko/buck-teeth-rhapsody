// 新音符资产带不透明白色画布。仅隐藏白色纸面，让原音符可叠在已有深色五线谱素材上。
shader_type canvas_item;
render_mode unshaded;

void fragment() {
    vec4 color = texture(TEXTURE, UV);
    // 灰紫色音符的最低分量约为 96/255。把白纸混入的边缘还原为透明覆盖率，避免留下白边。
    float paper = min(color.r, min(color.g, color.b));
    float coverage = clamp((1.0 - paper) / (1.0 - 96.0 / 255.0), 0.0, 1.0);
    color.rgb = clamp((color.rgb - vec3(1.0 - coverage)) / max(coverage, 0.0001), vec3(0.0), vec3(1.0));
    color.a *= coverage;
    COLOR = color;
}
