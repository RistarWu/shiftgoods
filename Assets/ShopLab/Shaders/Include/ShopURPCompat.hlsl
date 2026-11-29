#ifndef SHOP_URP_COMPAT_INCLUDED
#define SHOP_URP_COMPAT_INCLUDED

// Built-in 着色器在 URP 下的最小兼容层。
//
// 关键：CGPROGRAM 会自动引入 Built-in 的 HLSLSupport.cginc 与 UnityShaderVariables.cginc，
// 因此不能再去 include URP 的 Core.hlsl（会 _Time / UNITY_MATRIX_P 等重复定义）。
// 这里保留 UnityCG.cginc 的全部能力，只补上 URP 独有、而 Built-in 没有的全局变量。
//
// 商店的光照、阴影图集、描边数据全部由 ShopLights 以全局数组喂给着色器，
// 所以只需要主灯方向/颜色这两个 URP 全局即可，不依赖 URP 的光照函数。

#include "UnityCG.cginc"

// URP 的主灯全局（URP 每帧设置；Built-in 的 _WorldSpaceLightPos0/_LightColor0 在 SRP 下不更新）。
float4 _MainLightPosition;
float4 _MainLightColor;

// 与 Built-in 语义对齐：平行光的 w = 0。
#define UnityWorldSpaceLightDir(worldPos) normalize(_MainLightPosition.xyz - (worldPos) * _MainLightPosition.w)
#define _LightColor0 _MainLightColor

// 托管路径不使用 Unity 的屏幕空间阴影；回退路径退化为无阴影。
#define UnityComputeForwardShadows(a, b, c) 1.0

// Built-in 点光 Pass 仍引用这些符号（URP 下该 Pass 不再被调度），给出占位声明。
sampler2D _ShopDummyLightTexture0;
sampler2D _ShopDummyLightTexture1;
float4 _ShopDummyLightPositionRange;
float4x4 _ShopDummyWorldToLight;
#define _LightTexture0 _ShopDummyLightTexture0
#define _LightTextureB0 _ShopDummyLightTexture1
#define _LightPositionRange _ShopDummyLightPositionRange
#define unity_WorldToLight _ShopDummyWorldToLight

#endif // SHOP_URP_COMPAT_INCLUDED
