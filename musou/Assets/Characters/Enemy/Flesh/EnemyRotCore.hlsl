// Как труп тихо тает в своей же крови. Наросты и одежда остаются от живого врага (EnemyFleshCore.hlsl), здесь только то, как они гаснут.
// Автор просил, чтобы исчезание не цепляло взгляд: ни пузырей, ни вспышек, ни резких краёв, только медленные мягкие переходы.
// К земле тело прижимает EnemyCorpses.cs.
#ifndef MUSOU_ENEMY_ROT_CORE
#define MUSOU_ENEMY_ROT_CORE

// Сколько в этом месте уже крови: 0 тело как было, 1 цвет лужи. Сначала пропитывается низ и бока, верх последним.
float FleshSoaked(float3 p, float3 normal, float seed, float melt)
{
    float spot = FleshNoise(p * 6.0 + FleshLuck(seed, 90u) * 40.0).x * 0.5 + 0.5, above = normal.y * 0.5 + 0.5;
    return smoothstep(0.0, 0.6, smoothstep(0.0, 0.7, melt) * 1.50 - 0.60 * above - 0.30 * spot);
}
#endif
