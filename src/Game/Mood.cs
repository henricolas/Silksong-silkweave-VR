using UnityEngine;

namespace SilksongVR
{
    // Ideas 5, tanda B: la sala reacciona a lo que pasa en el juego. Solo cambia la luz de la sala virtual (suelo, paredes,
    // neblina) y la fuerza de la luz ambiental, en el nativo (SVR_SetMood); no toca nada del juego.
    //   Cinemáticas: la sala se oscurece y la luz ambiental se intensifica, como en un cine.
    //   Descansando en un banco: luz más cálida y algo más suave.
    //   Daño a Hornet: un parpadeo rojo que se apaga en ~0,4 s.
    internal static class Mood
    {
        public static float Amount;  // 0 apagado, 1 entero
        static Vector3 rgb = Vector3.one;
        static float glow = 1f, flash;
        static Vector4 sent = new Vector4(-1, -1, -1, -1);
        static bool benchMissing;

        public static void Damaged() { flash = 1f; }

        static bool AtBench()
        {
            if (benchMissing) return false;
            try { var pd = PlayerData.instance; return pd != null && pd.atBench; }
            catch (System.Exception) { benchMissing = true; return false; }
        }

        public static void Tick()
        {
            if (Plugin.Rig == null || !Plugin.Rig.Active || NativeBridge.SetMood == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float k = Mathf.Clamp01(Amount);
            var gc = GameRefs.Cameras;
            Vector3 wantRgb = Vector3.one;
            float wantGlow = 1f;
            if (k > 0f)
            {
                if (gc != null && gc.IsInCinematic) { wantRgb = Vector3.one * 0.35f; wantGlow = 2f; }
                else if (AtBench()) { wantRgb = new Vector3(1.3f, 1.0f, 0.7f); wantGlow = 1.3f; }
                wantRgb = Vector3.Lerp(Vector3.one, wantRgb, k);
                wantGlow = Mathf.Lerp(1f, wantGlow, k);
            }
            float a = 1f - Mathf.Exp(-dt / 0.8f);
            rgb = Vector3.Lerp(rgb, wantRgb, a);
            glow = Mathf.Lerp(glow, wantGlow, a);
            flash *= Mathf.Exp(-dt / 0.35f);
            var outRgb = rgb;
            float outGlow = glow;
            if (k > 0f && flash > 0.01f)
            {
                outRgb = Vector3.Lerp(rgb, new Vector3(2.2f, 0.3f, 0.25f), flash * k);
                outGlow = glow * (1f + 1.5f * flash * k);
            }
            var v = new Vector4(outRgb.x, outRgb.y, outRgb.z, outGlow);
            if ((v - sent).sqrMagnitude < 0.00001f) return;
            sent = v;
            NativeBridge.SetMood(v.x, v.y, v.z, v.w);
        }
    }
}
