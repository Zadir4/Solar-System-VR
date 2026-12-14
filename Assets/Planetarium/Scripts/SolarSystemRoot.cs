using UnityEngine;

namespace Planetarium
{
    /// <summary>
    /// Корень солнечной системы: параметры масштаба и наклона, обновление орбит и вращения,
    /// размещение перед пользователем.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class SolarSystemRoot : MonoBehaviour
    {
        static readonly int s_SunPosId = Shader.PropertyToID("_PlanetariumSunPos");

        public SimulationClock clock;
        public CelestialBody sun;
        [Tooltip("Тела в порядке обновления: сначала родители (Земля раньше Луны)")]
        public CelestialBody[] bodies;
        public OrbitLine[] orbitLines;
        public AsteroidBelt asteroidBelt;

        [Header("Сжатие расстояний: r_vis = k · a^p (м, а.е.)")]
        [Min(0.01f)] public float distanceK = 0.55f;
        [Range(0.2f, 1f)] public float distanceP = 0.37f;

        [Header("Сжатие размеров: d = s · R^q (R в радиусах Земли)")]
        [Min(0.001f)] public float sizeS = 0.058f;
        [Range(0.1f, 1f)] public float sizeQ = 0.35f;
        [Tooltip("Минимальный визуальный радиус, м")]
        public float minVisualRadius = 0.017f;
        [Tooltip("Радиус Солнца не больше этой доли перигелия Меркурия")]
        [Range(0.2f, 0.9f)] public float sunMaxFractionOfMercuryPerihelion = 0.55f;
        [Tooltip("Коллайдер больше визуального радиуса во столько раз")]
        public float colliderScale = 1.35f;
        [Tooltip("Минимальный радиус коллайдера, м: в маленькие тела легко попасть лучом")]
        public float minColliderRadius = 0.045f;
        [Tooltip("Размер ореола Солнца в радиусах Солнца")]
        public float sunHaloSize = 4.5f;

        [Header("Вращение вокруг оси")]
        [Tooltip("Визуальная скорость вращения Земли, град/с; остальные — по сжатой шкале")]
        public float spinBaseDegPerSec = 30f;
        [Range(0f, 1f)] public float spinExponent = 0.5f;

        [Header("Размещение перед пользователем")]
        [Min(0.05f)] public float systemScale = 1f;
        [Tooltip("Расстояние от глаз до Солнца по горизонтали, м")]
        public float distanceFromUser = 2.4f;
        [Tooltip("Смещение по высоте относительно глаз, м")]
        public float heightOffset = -0.1f;
        [Tooltip("Наклон плоскости эклиптики к зрителю, градусы")]
        [Range(0f, 45f)] public float tiltTowardViewerDeg = 18f;

        [Header("Орбиты")]
        [Tooltip("Общая непрозрачность линий орбит (умножается на альфу цвета орбиты)")]
        [Range(0f, 1f)] public float orbitOpacity = 0.3f;

        bool m_OrbitsBuilt;

        void Awake()
        {
            ApplyScales();
        }

        void Start()
        {
            BuildOrbitLines();
        }

        /// <summary>Рассчитывает визуальные радиусы, коллайдеры и множители орбит по параметрам сжатия.</summary>
        public void ApplyScales()
        {
            transform.localScale = Vector3.one * systemScale;
            if (bodies == null) return;

            float mercuryPerihelion = float.MaxValue;
            foreach (var b in bodies)
            {
                if (b == null || b.data == null) continue;
                var d = b.data;
                if (d.kind == CelestialBodyKind.Planet)
                {
                    b.orbitScale = OrbitMath.OrbitScale(d.semiMajorAxisAU, distanceK, distanceP);
                    mercuryPerihelion = Mathf.Min(mercuryPerihelion, (float)(d.semiMajorAxisAU * (1 - d.eccentricity)) * b.orbitScale);
                }
                else if (d.kind == CelestialBodyKind.Moon)
                {
                    // Орбита спутника — отдельный визуальный радиус вокруг родителя, форма эллипса сохраняется
                    b.orbitScale = d.semiMajorAxisAU > 0 ? (float)(d.satelliteVisualOrbitRadius / d.semiMajorAxisAU) : 0f;
                }
                else b.orbitScale = 0f;

                b.visualRadius = OrbitMath.VisualRadius(d.meanRadiusKm, sizeS, sizeQ, minVisualRadius);
            }

            foreach (var b in bodies)
            {
                if (b == null || b.data == null) continue;
                if (b.data.kind == CelestialBodyKind.Star && mercuryPerihelion < float.MaxValue)
                    b.visualRadius = Mathf.Min(b.visualRadius, mercuryPerihelion * sunMaxFractionOfMercuryPerihelion);

                if (b.spinPivot != null && b.spinPivot.childCount > 0)
                    b.spinPivot.GetChild(0).localScale = Vector3.one * b.visualRadius;
                if (b.ringRenderer != null)
                    b.ringRenderer.transform.localScale = Vector3.one * b.visualRadius;
                if (b.haloRenderer != null)
                    b.haloRenderer.transform.localScale = Vector3.one * (b.visualRadius * sunHaloSize);
                if (b.hitCollider != null)
                    b.hitCollider.radius = Mathf.Max(b.visualRadius * colliderScale, minColliderRadius / Mathf.Max(0.05f, systemScale));
                if (b.labelAnchor != null)
                    b.labelAnchor.localPosition = Vector3.up * (b.visualRadius * (b.data.hasRings ? 1.6f : 1f) + 0.02f);
                if (b.tiltPivot != null)
                    b.tiltPivot.localRotation = Quaternion.FromToRotation(Vector3.up, b.data.PoleDirectionUnity());
            }
        }

        public void BuildOrbitLines()
        {
            if (clock == null || orbitLines == null) return;
            double T = clock.Centuries;
            foreach (var line in orbitLines)
            {
                if (line == null || line.data == null) continue;
                line.opacity = orbitOpacity;
                float scale = 1f;
                foreach (var b in bodies)
                    if (b != null && b.data == line.data) { scale = b.orbitScale; break; }
                line.Build(T, scale);
            }
            m_OrbitsBuilt = true;
        }

        /// <summary>Обновление позиций в редакторе (для превью собранной сцены).</summary>
        public void EditorPreview()
        {
            if (clock != null) clock.Initialize();
            ApplyScales();
            UpdateBodies();
            BuildOrbitLines();
        }

        void Update()
        {
            if (!m_OrbitsBuilt) BuildOrbitLines();
            UpdateBodies();
        }

        void UpdateBodies()
        {
            if (clock == null || bodies == null) return;
            double T = clock.Centuries;
            double simSeconds = clock.SimSeconds;
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (b == null) continue;
                b.UpdateOrbit(T);
                b.UpdateSpin(T, simSeconds, spinBaseDegPerSec, spinExponent);
            }
        }

        void LateUpdate()
        {
            if (sun != null)
                Shader.SetGlobalVector(s_SunPosId, sun.transform.position);
        }

        /// <summary>Целевая поза корня перед пользователем (учитывает высоту головы и горизонтальное направление взгляда).</summary>
        public void ComputePlacement(Transform head, out Vector3 position, out Quaternion rotation)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            position = head.position + fwd * distanceFromUser + Vector3.up * heightOffset;
            // Отрицательный угол вокруг локальной X поднимает дальний край эклиптики: орбиты видны как эллипсы
            rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(-tiltTowardViewerDeg, 0f, 0f);
        }

        public void PlaceInFront(Transform head)
        {
            ComputePlacement(head, out var p, out var r);
            transform.SetPositionAndRotation(p, r);
        }

        /// <summary>Затухание всего, кроме выбранного тела.</summary>
        public void SetFadeExcept(CelestialBody except, float fade)
        {
            if (bodies != null)
                foreach (var b in bodies)
                    if (b != null && b != except) b.SetFade(fade);
            if (orbitLines != null)
                foreach (var l in orbitLines)
                    if (l != null) l.SetFade(fade);
            if (asteroidBelt != null) asteroidBelt.SetFade(fade);
        }
    }
}
