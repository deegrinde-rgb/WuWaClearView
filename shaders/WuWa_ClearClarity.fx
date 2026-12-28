// SPDX-License-Identifier: GPL-3.0-only
// WuWaClearView 自研超轻量画面通透滤镜（零外部头文件依赖）
// 轻度洗去场景灰雾感，提升色彩通透度并保护肤色与暗部细节。

texture BackBufferTex : COLOR;
sampler BackBufferSampler { Texture = BackBufferTex; };

uniform float ClarityStrength <
    ui_type = "slider";
    ui_min = 0.0;
    ui_max = 1.0;
    ui_step = 0.02;
    ui_label = "通透去灰强度 (Clarity)";
    ui_tooltip = "轻微提升中调反差，消除画面灰蒙感，推荐 0.15 ~ 0.35";
> = 0.22;

uniform float VibranceBoost <
    ui_type = "slider";
    ui_min = -0.20;
    ui_max = 0.40;
    ui_step = 0.02;
    ui_label = "自然鲜明度 (Vibrance)";
    ui_tooltip = "只对低饱和度区域轻微提色，保护人物肤色不过曝";
> = 0.10;

uniform float BlackFloor <
    ui_type = "slider";
    ui_min = 0.0;
    ui_max = 0.04;
    ui_step = 0.002;
    ui_label = "微暗部收紧 (Black Level)";
    ui_tooltip = "极轻度压实黑位，推荐 0.004 ~ 0.012";
> = 0.006;

void ClearViewClarity_VS(in uint id : SV_VertexID, out float4 position : SV_Position, out float2 texcoord : TEXCOORD)
{
    texcoord.x = (id == 2) ? 2.0 : 0.0;
    texcoord.y = (id == 1) ? 2.0 : 0.0;
    position = float4(texcoord * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
}

float3 ClearClarity_PS(float4 vpos : SV_Position, float2 uv : TEXCOORD) : SV_Target
{
    float3 col = tex2D(BackBufferSampler, uv).rgb;

    // 1. 微暗部去灰（保持高光与暗部柔和过渡）
    col = saturate((col - BlackFloor) / max(1.0 - BlackFloor, 1e-4));

    // 2. 柔顺 S 曲线中调通透增强
    float3 scurve = col * col * (3.0 - 2.0 * col);
    col = lerp(col, scurve, ClarityStrength * 0.45);

    // 3. 自然鲜明度（仅增强低饱和区域，防止红/蓝溢出和人物肤色发黄）
    float luma = dot(col, float3(0.2126, 0.7152, 0.0722));
    float mx = max(col.r, max(col.g, col.b));
    float mn = min(col.r, min(col.g, col.b));
    float sat = mx - mn;
    float vibrance = VibranceBoost * (1.0 - sat);
    col = saturate(lerp(float3(luma, luma, luma), col, 1.0 + vibrance));

    return col;
}

technique WuWa_ClearClarity <
    ui_label = "WuWaClearView 通透去灰";
    ui_tooltip = "轻量中调通透与肤色保护型自然鲜明度增强";
>
{
    pass
    {
        VertexShader = ClearViewClarity_VS;
        PixelShader = ClearClarity_PS;
    }
}
