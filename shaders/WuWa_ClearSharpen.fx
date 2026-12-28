// SPDX-License-Identifier: GPL-3.0-only
// WuWaClearView 自研超轻量自适应对比度微锐化滤镜（零外部头文件依赖）
// 专为《鸣潮》TAA / DLSS 软边缘优化：提升角色服饰与发丝精细度，几乎零性能损耗。

texture BackBufferTex : COLOR;
sampler BackBufferSampler { Texture = BackBufferTex; };

uniform float Sharpness <
    ui_type = "slider";
    ui_min = 0.0;
    ui_max = 1.0;
    ui_step = 0.02;
    ui_label = "锐化强度 (Sharpness)";
    ui_tooltip = "自适应对比度微锐化，推荐 0.25 ~ 0.45";
> = 0.35;

uniform float ClampLimit <
    ui_type = "slider";
    ui_min = 0.01;
    ui_max = 0.20;
    ui_step = 0.005;
    ui_label = "振铃抑制上限 (Anti-Ringing)";
    ui_tooltip = "限制高对比边缘过冲，防止发丝和线条出现白边";
> = 0.06;

void ClearView_VS(in uint id : SV_VertexID, out float4 position : SV_Position, out float2 texcoord : TEXCOORD)
{
    texcoord.x = (id == 2) ? 2.0 : 0.0;
    texcoord.y = (id == 1) ? 2.0 : 0.0;
    position = float4(texcoord * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
}

float3 ClearSharpen_PS(float4 vpos : SV_Position, float2 uv : TEXCOORD) : SV_Target
{
    float2 px = float2(BUFFER_RCP_WIDTH, BUFFER_RCP_HEIGHT);

    float3 c = tex2D(BackBufferSampler, uv).rgb;
    float3 n = tex2D(BackBufferSampler, uv + float2(0.0, -px.y)).rgb;
    float3 s = tex2D(BackBufferSampler, uv + float2(0.0,  px.y)).rgb;
    float3 w = tex2D(BackBufferSampler, uv + float2(-px.x, 0.0)).rgb;
    float3 e = tex2D(BackBufferSampler, uv + float2( px.x, 0.0)).rgb;

    float3 mn = min(c, min(min(n, s), min(w, e)));
    float3 mx = max(c, max(max(n, s), max(w, e)));

    // 局部对比度自适应权重：平缓区和过亮/过暗边缘自动降低锐化防止噪点
    float3 amp = saturate(min(mn, 1.0 - mx) / max(mx, 1e-4));
    amp = sqrt(amp);

    float3 avg = 0.25 * (n + s + w + e);
    float3 diff = clamp((c - avg) * (Sharpness * 1.65) * amp, -ClampLimit, ClampLimit);
    return saturate(c + diff);
}

technique WuWa_ClearSharpen <
    ui_label = "WuWaClearView 自适应微锐化";
    ui_tooltip = "零外部依赖轻量锐化，改善角色建模细节清晰度";
>
{
    pass
    {
        VertexShader = ClearView_VS;
        PixelShader = ClearSharpen_PS;
    }
}
