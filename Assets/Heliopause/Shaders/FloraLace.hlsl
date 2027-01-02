// Pale scales on the wettest moss. Project onto the cap of the rock and
// thin out before the projection stretches down the vertical faces.
float _HideMossLace;

void MossLace(float2 metres, float pixel, float cover, float3 face, inout float3 n, inout float3 green)
{
    [branch] if (cover <= 0 || _HideMossLace > 0) return;

    // Jittered cells (Worley). A centre stays at least .22 cells inside
    // its square, so only the four squares at the nearest corner can reach us.
    float2 p = metres * 1.12;
    float2 corner = floor(p + .5);
    [loop] for (int k = 0; k < 4; k++)
    {
        float2 cell = corner - float2(k & 1, k >> 1);
        float3 seed = frac(cell.xyx * float3(.1031,.1030,.0973));
        seed += dot(seed,seed.yzx + 33.33);
        seed = frac((seed.xxy + seed.yzz) * seed.zyx);
        float radius = .22 + .19 * seed.z;
        float2 d = (p - cell - .22 - .56 * seed.xy) / radius;
        float r = length(d);
        [branch] if (r < 1.12 && seed.x + seed.y > .5)
        {
            float aa = clamp(pixel * 1.12 / radius,.006,.11);
            float2 radial = d / max(.001,r);
            float2 tangent = float2(-radial.y,radial.x);
            float angle = atan2(d.y,d.x + .00001) + 6.28 * seed.y;
            // Each younger whorl covers the roots of the last. Sweep the
            // points sideways, with a pale lip and shade beneath each one.
            float3 scales = green;
            float2 tilt = 0;
            float mask = 0;
            [unroll] for (int j = 0; j < 4; j++)
            {
                float reach = 1 - .24 * j;
                float phase = (12 - 2*j) * (angle + .85*r + 2.4*j);
                float wave = frac(phase / 6.2831853) * 2 - 1;
                float edge = reach - .15*abs(wave) - r;
                float lobe = smoothstep(-aa,aa,edge);
                float rim = 1 - smoothstep(.005,.028 + aa,abs(edge));
                float fold = 1 - wave*wave;
                float light = .48 + .32*fold + .24*wave + .14*r;
                float3 leaf = lerp(float3(.065,.19,.125),float3(.26,.54,.36),light);
                leaf *= lerp(.58,1,smoothstep(.015,.23,r));
                leaf += float3(.24,.28,.19)*rim;
                scales *= .48 + .52*smoothstep(0,.085 + aa,-edge);
                scales = lerp(scales,leaf,lobe);
                tilt = lerp(tilt,.46*wave*tangent + (.24-.55*rim)*radial,lobe);
                mask = max(mask,lobe);
            }
            float shadow = 1 - smoothstep(.92,1.12,r);
            green = lerp(green,scales,cover * max(mask,shadow));
            float3 slope = float3(tilt.x,0,tilt.y);
            n = normalize(lerp(n,face + slope - face*dot(face,slope),.85*cover*mask));
        }
    }
}
