using System.Collections.Generic;
using UnityEngine;

namespace SilksongVR
{
    // Renderiza el juego una vez por ojo, desde el mismo tick, en la textura de ese ojo.
    //
    // Silksong dibuja el mundo con tres cámaras encadenadas, todas hijas de tk2dCamera (ver docs/game-notes.md):
    //   Darkness Camera (40) -> RT de oscuridad
    //   BlurCamera (45)      -> RT del fondo lejano difuminado (más allá del corte near/far, que cambia por escena)
    //   tk2dCamera (50)      -> plano jugable y primer plano; pega las RT anteriores con un blit en coordenadas de pantalla
    // y luego HudCamera (100, ortográfica) dibuja HUD y menús encima. Para cada ojo se renderizan las tres del mundo
    // desde la posición de ese ojo y con la misma proyección descentrada, así el fondo pegado en pantalla casa con el
    // primer plano. HudCamera se dibuja tal cual (sin paralaje, sobre el stage) hasta la Fase 7.
    //
    // Geometría (como OriVR): el ojo en reposo ocupa el sitio de la cámara del juego, así se conserva la perspectiva
    // original; el desplazamiento del ojo en la sala, en metros, se pasa a unidades del juego con el ancho del stage.
    // La proyección descentrada hace que el plano z = planeZ del juego caiga exactamente sobre el rectángulo del stage.
    internal static class EyeRenderer
    {
        public static float Separation = 1.5f;  // fuerza de la separación entre ojos (1 = natural)
        public static float HeadScale = -1f;    // unidades del juego que se mueve la cámara por metro de cabeza (<0: natural, la misma escala que el stage)
        public static float PopOut;             // 0: el plano jugable queda sobre el stage; más alto acerca la escena

        // true mientras se renderizan los ojos (para parches y diagnóstico).
        public static bool InEyeRender;

        // Tiempo de CPU acumulado (ms) en las cámaras del mundo y en el HUD; XrRig los lee y los pone a cero.
        public static float WorldMs, HudMs;
        static readonly System.Diagnostics.Stopwatch lap = new System.Diagnostics.Stopwatch();
        static float Lap() { float ms = (float)lap.Elapsed.TotalMilliseconds; lap.Restart(); return ms; }

        static readonly List<Camera> worldCams = new List<Camera>();
        static bool loggedCams;

        // headLocal / eyeLocal: posición de la cabeza y de cada ojo respecto al punto de vista del recentrado, en metros y
        // en ejes de Unity (x derecha, y arriba, z hacia delante). XrRig convierte las de OpenXR (z hacia atrás).
        public static bool Render(Vector3 headLocal, Vector3 eyeLocal0, Vector3 eyeLocal1, float stageWidth, RenderTexture rt0, RenderTexture rt1)
        {
            var gc = GameCameras.SilentInstance;
            if (gc == null || gc.mainCamera == null) return false;
            var main = gc.mainCamera;
            var hud = gc.hudCamera;

            worldCams.Clear();
            foreach (var c in main.GetComponentsInChildren<Camera>(true))
                if (c != main) worldCams.Add(c);
            worldCams.Sort((a, b) => a.depth.CompareTo(b.depth));
            worldCams.Add(main);
            if (!loggedCams)
            {
                loggedCams = true;
                var names = new List<string>();
                foreach (var c in worldCams) names.Add(c.name + "(" + c.depth + ")");
                Plugin.Log.LogInfo("Cámaras del mundo por ojo: " + string.Join(", ", names) + (hud != null ? " + " + hud.name : ""));
            }

            // Inventario y otras pantallas congeladas: ver FrozenView.
            bool frozen = FrozenView.Active(out var frozenPlane, out var frozenCam, out float frozenBlur);

            float dist = -main.transform.position.z;  // el plano jugable es z = 0
            if (dist < 1f) dist = 38.1f;
            float aspect = rt0.width / (float)rt0.height;
            float halfH = dist * Mathf.Tan(main.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float unitsPerMetre = 2f * halfH * aspect / Mathf.Max(0.1f, stageWidth);
            float planeZ = PopOut * dist;

            InEyeRender = true;
            lap.Restart();
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    var rt = i == 0 ? rt0 : rt1;
                    var eye = i == 0 ? eyeLocal0 : eyeLocal1;
                    // Separación entre ojos y movimiento de la cabeza por separado, para poder ajustarlos cada uno.
                    var local = (eye - headLocal) * (Separation * unitsPerMetre) + headLocal * (HeadScale < 0f ? unitsPerMetre : HeadScale);
                    float x = local.x;
                    float y = local.y;
                    // Acercarse al stage (z positivo hacia delante en Unity) acerca la cámara al plano.
                    float eyeDist = Mathf.Max(dist - local.z, dist * 0.25f);
                    // near/far son relativos a la cámara: al mover el ojo en z se mueven con él. Se corrigen para que los
                    // cortes queden fijos en el mundo; si no, el corte entre BlurCamera y la principal se desplaza al acercar
                    // la cabeza y los objetos cercanos a él saltan de una cámara (y de un plano) a otra.
                    float dz = eyeDist - dist;

                    var old = RenderTexture.active;
                    RenderTexture.active = rt;
                    GL.Clear(true, true, Color.black);
                    RenderTexture.active = old;

                    foreach (var cam in worldCams)
                    {
                        if (!cam.isActiveAndEnabled && !(frozen && cam == frozenCam && cam.gameObject.activeInHierarchy)) continue;
                        var view = cam.worldToCameraMatrix;
                        float savedNear = cam.nearClipPlane, savedFar = cam.farClipPlane;
                        float n = Mathf.Max(savedNear + dz, 0.05f);
                        float f = Mathf.Max(savedFar + dz, n + 0.01f);
                        // También las propiedades near/far, no solo la matriz: Unity las usa para descartar objetos, y si se
                        // quedan sin mover hay una franja que ninguna cámara dibuja (comprobado con F11: un objeto junto al
                        // corte desaparecía, salía borroso o nítido según la distancia de la cabeza).
                        cam.nearClipPlane = n;
                        cam.farClipPlane = f;
                        var eyeView = Matrix4x4.TRS(new Vector3(-x, -y, -dz), Quaternion.identity, Vector3.one) * view;
                        var eyeProj = EyeProjection(n, f, halfH, aspect, dist, x, y, eyeDist, planeZ);
                        cam.worldToCameraMatrix = eyeView;
                        cam.projectionMatrix = eyeProj;
                        cam.cullingMatrix = eyeProj * eyeView;
                        if (cam == main)
                        {
                            var savedTarget = cam.targetTexture;
                            cam.targetTexture = rt;
                            cam.Render();
                            cam.targetTexture = savedTarget;
                        }
                        else
                        {
                            cam.Render();  // a su propia RT, que la principal pega a continuación
                        }
                        cam.ResetCullingMatrix();
                        cam.ResetWorldToCameraMatrix();
                        cam.ResetProjectionMatrix();
                        cam.nearClipPlane = savedNear;
                        cam.farClipPlane = savedFar;
                    }

                    WorldMs += Lap();

                    if (hud != null && hud.isActiveAndEnabled)
                    {
                        // El HUD y la UI se dibujan al tamaño de la pantalla, el mismo que usa el juego para el monitor.
                        // Si HudCamera cambia de tamaño de imagen, los canvas se reconstruyen enteros dos veces por frame
                        // (muy caro en el menú de título). Se dibuja sobre una copia del ojo a ese tamaño y se devuelve.
                        var big = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, rt.format);
                        Graphics.Blit(rt, big);
                        RenderTexture frozenTex = frozen ? FrozenView.Apply(frozenPlane, rt, frozenBlur) : null;
                        var savedTarget = hud.targetTexture;
                        hud.targetTexture = big;
                        hud.Render();
                        hud.targetTexture = savedTarget;
                        if (frozen) FrozenView.Restore(frozenPlane, frozenTex);
                        Graphics.Blit(big, rt);
                        RenderTexture.ReleaseTemporary(big);
                    }
                    HudMs += Lap();
                }
            }
            finally { InEyeRender = false; }
            return true;
        }

        // Frustum descentrado para un ojo desplazado (eyeX, eyeY) y a eyeDist del plano z = 0, que hace caer el rectángulo
        // que la cámara plana ve en z = planeZ justo en los bordes de la imagen. Todo en unidades del juego.
        // Igual que RenderTests.EyeProjection de OriVR, pero con near/far de cada cámara: BlurCamera empieza donde
        // termina la principal, y los dos tienen que proyectar x/y igual para que el blit en pantalla case.
        static Matrix4x4 EyeProjection(float n, float f, float halfH0, float aspect, float dist, float eyeX, float eyeY, float eyeDist, float planeZ)
        {
            float grow = (dist + planeZ) / dist;
            float halfH = halfH0 * grow;
            float halfW = halfH * aspect;
            float scale = n / (eyeDist + planeZ);
            float l = (-halfW - eyeX) * scale, r = (halfW - eyeX) * scale;
            float b = (-halfH - eyeY) * scale, t = (halfH - eyeY) * scale;
            var m = Matrix4x4.zero;
            m[0, 0] = 2f * n / (r - l);
            m[0, 2] = (r + l) / (r - l);
            m[1, 1] = 2f * n / (t - b);
            m[1, 2] = (t + b) / (t - b);
            m[2, 2] = -(f + n) / (f - n);
            m[2, 3] = -2f * f * n / (f - n);
            m[3, 2] = -1f;
            return m;
        }
    }
}
