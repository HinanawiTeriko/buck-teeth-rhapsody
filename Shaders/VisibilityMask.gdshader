// 固定全屏遮罩：直接使用提供的 RGBA 蒙版，不另外生成圆形或覆盖素材自带的边缘效果。
shader_type canvas_item;
// 遮罩颜色不受场景内灯光影响，源图透明开口负责露出下方世界与前景。
render_mode unshaded;

// source_color 让颜色按源图片解释；线性采样保留开口渐变，禁止纹理平铺产生重复开口。
uniform sampler2D mask_texture : source_color, filter_linear, repeat_disable;
// 以下尺寸与位置均使用逻辑视口坐标，C# 在更新时写入，默认值只作为初次加载的回退。
uniform vec2 viewport_size = vec2(1920.0, 1080.0);
// 整张蒙版的屏幕显示尺寸，远宽于窗口；不会把一整条走廊的源图挤进一屏。
uniform vec2 mask_screen_size = vec2(19196.2, 1080.0);
// 源图上与玩家对齐的归一化锚点，不要求透明开口恰好位于图片正中央。
uniform vec2 anchor_uv = vec2(0.5175895, 0.8578);
// 玩家锚点经当前 Camera2D 转换后的屏幕位置，不能用世界坐标代替。
uniform vec2 player_screen_position = vec2(960.0, 926.4);

void fragment() {
    // 当前像素 UV → 屏幕像素 → 相对玩家的位移 → 蒙版 UV，并补上源图锚点。
    // 当像素落在玩家锚点时，恰好采样 anchor_uv，所以开口会持续跟随玩家。
    vec2 mask_uv = (UV * viewport_size - player_screen_position) / mask_screen_size + anchor_uv;
    // 先限制采样坐标，再单独处理越界；防止对源图边缘以外的取样出现重复或不可控值。
    vec2 bounded_uv = clamp(mask_uv, vec2(0.0), vec2(1.0));
    vec4 veil = texture(mask_texture, bounded_uv);
    bool outside = any(lessThan(mask_uv, vec2(0.0))) || any(greaterThan(mask_uv, vec2(1.0)));
    // 超出素材区域时继续使用 alpha 约 0.98 的深色遮挡，避免边缘突然完全透明。
    // 图内保留素材本身的 RGB 和 alpha；alpha=0 的部分完全露出下方画面。
    COLOR = outside ? vec4(0.0, 0.0, 0.0745, 0.9804) : veil;
}
