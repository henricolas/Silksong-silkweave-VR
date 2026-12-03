using System;
using System.Collections.Generic;
using UnityEngine;

namespace SilksongVR
{
    // Ideas 3, tanda C (experimental): cambia la Z de algunos objetos solo mientras se dibujan los ojos, y los devuelve
    // a su sitio después. Así no toca la lógica ni la física del juego (la física 2D no usa la Z).
    //  - Relieve: Hornet y los enemigos se adelantan Relief unidades hacia la cámara y destacan sobre el escenario.
    //  - Primer plano: la decoración que ya está delante del plano jugable (z < 0) multiplica su Z por Foreground.
    // Cada objeto movido se escala y se recoloca hacia el centro de la cámara para que, visto desde el centro, ocupe lo
    // mismo que antes: solo cambia la diferencia entre los ojos (la profundidad), no el encuadre.
    internal static class DepthBoost
    {
        public static float Relief;          // unidades del juego hacia la cámara (0 = apagado)
        public static float Foreground = 1f; // multiplicador de la Z del primer plano (1 = apagado)

        struct Saved { public Transform t; public Vector3 pos, scale; public Rigidbody2D rb; public Vector2 rbPos; public float rbRot; }
        static readonly List<Saved> saved = new List<Saved>();
        static readonly List<Transform> actors = new List<Transform>(), front = new List<Transform>();
        static readonly HashSet<Transform> set = new HashSet<Transform>();
        static float nextScan;

        public static bool Enabled => Relief > 0.01f || Mathf.Abs(Foreground - 1f) > 0.01f;

        // Lista de objetos a mover, renovada dos veces por segundo (solo los visibles en el último frame del monitor).
        static void Scan(Camera main)
        {
            nextScan = Time.unscaledTime + 0.5f;
            actors.Clear(); front.Clear(); set.Clear();
            if (Relief > 0.01f)
            {
                var hero = HeroController.SilentInstance;
                if (hero != null) actors.Add(hero.transform);
                foreach (var hm in UnityEngine.Object.FindObjectsByType<HealthManager>(FindObjectsSortMode.None))
                    if (hm != null && hm.isActiveAndEnabled && Mathf.Abs(hm.transform.position.z) < 2f) actors.Add(hm.transform);
            }
            if (Mathf.Abs(Foreground - 1f) > 0.01f)
            {
                int mask = main.cullingMask;
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!r.enabled || !r.isVisible || (mask & (1 << r.gameObject.layer)) == 0) continue;
                    if (r.transform.position.z < -0.5f) front.Add(r.transform);
                }
            }
            foreach (var t in actors) set.Add(t);
            foreach (var t in front) set.Add(t);
            // Solo los de más arriba: si se movieran padre e hijo, el hijo se movería dos veces.
            actors.RemoveAll(HasMovedAncestor);
            front.RemoveAll(t => actors.Contains(t) || HasMovedAncestor(t));
        }

        static bool HasMovedAncestor(Transform t)
        {
            for (var p = t.parent; p != null; p = p.parent) if (set.Contains(p)) return true;
            return false;
        }

        public static void Apply(Camera main)
        {
            saved.Clear();
            if (!Enabled || main == null) return;
            if (Time.unscaledTime >= nextScan) Scan(main);
            var cam = main.transform.position;
            float camDist = -cam.z;
            if (camDist < 1f) return;
            // Nada puede pasar del plano cercano de la cámara principal (lo que quede delante no se dibujaría).
            float minZ = cam.z + main.nearClipPlane + 1f;
            try
            {
                foreach (var t in actors) Move(t, cam, camDist, Mathf.Max(t.position.z - Relief, minZ));
                foreach (var t in front)
                {
                    float z = t.position.z;
                    Move(t, cam, camDist, Mathf.Max(z * Foreground, Mathf.Min(z, minZ)));
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("DepthBoost: " + e.Message); }
        }

        static void Move(Transform t, Vector3 cam, float camDist, float newZ)
        {
            if (t == null) return;
            var p = t.position;
            if (Mathf.Abs(newZ - p.z) < 0.001f) return;
            // Con Rigidbody2D (Hornet, enemigos), lo que se ve es la posición interpolada, no la del cuerpo. Al devolver el
            // transform, la física copiaría esa posición (que va un poco por detrás) al cuerpo y lo frenaría en cada frame:
            // Hornet iba a cámara lenta y a tirones. Se guarda también la del cuerpo para devolvérsela tal cual.
            var rb = t.GetComponent<Rigidbody2D>();
            saved.Add(new Saved { t = t, pos = p, scale = t.localScale, rb = rb,
                rbPos = rb != null ? rb.position : Vector2.zero, rbRot = rb != null ? rb.rotation : 0f });
            // Visto desde la cámara, un objeto a distancia D se ve con tamaño 1/D: al acercarlo se encoge y se acerca al
            // centro en la misma proporción, y el ojo central lo sigue viendo igual.
            float k = (newZ - cam.z) / (p.z - cam.z);
            t.position = new Vector3(cam.x + (p.x - cam.x) * k, cam.y + (p.y - cam.y) * k, newZ);
            t.localScale = t.localScale * k;
        }

        public static void Restore()
        {
            if (saved.Count == 0) return;
            bool bodies = false;
            for (int i = saved.Count - 1; i >= 0; i--)
            {
                var s = saved[i];
                if (s.t == null) continue;
                s.t.localScale = s.scale;
                s.t.position = s.pos;
                if (s.rb != null) bodies = true;
            }
            if (bodies)
            {
                // Primero se pasa a la física el transform ya devuelto (para que no lo haga en el próximo paso), y luego cada
                // cuerpo recupera su posición real.
                Physics2D.SyncTransforms();
                foreach (var s in saved)
                {
                    if (s.rb == null) continue;
                    s.rb.position = s.rbPos;
                    s.rb.rotation = s.rbRot;
                }
            }
            saved.Clear();
        }
    }
}
