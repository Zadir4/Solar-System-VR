using UnityEngine;

namespace Planetarium
{
    public enum CelestialBodyKind
    {
        Star,
        Planet,
        Moon
    }

    /// <summary>
    /// Данные одного небесного тела: тексты, орбитальные элементы, физические и визуальные параметры.
    /// Ассеты создаёт и обновляет Editor-импортёр (Planetarium → Import Data).
    /// </summary>
    [CreateAssetMenu(menuName = "Planetarium/Celestial Body Data", fileName = "CelestialBody")]
    public class CelestialBodyData : ScriptableObject
    {
        [Header("Идентификация")]
        public string id;
        public string displayName;
        [TextArea(4, 20)] public string description;
        public CelestialBodyKind kind = CelestialBodyKind.Planet;
        [Tooltip("Порядок в списке (от Солнца наружу)")]
        public int order;

        [Header("Модель")]
        [Tooltip("Имя дочернего объекта в исходной модели (GLB)")]
        public string modelNodeName;
        public Mesh mesh;
        public Texture2D albedo;

        [Header("Орбитальные элементы, эпоха J2000 (JPL, E.M. Standish, таблица 1, 1800–2050)")]
        [Tooltip("Большая полуось a, а.е.")] public double semiMajorAxisAU;
        [Tooltip("Изменение a за юлианское столетие, а.е./стол.")] public double semiMajorAxisRate;
        [Tooltip("Эксцентриситет e")] public double eccentricity;
        [Tooltip("Изменение e за столетие")] public double eccentricityRate;
        [Tooltip("Наклонение i, градусы")] public double inclinationDeg;
        [Tooltip("Изменение i, град./стол.")] public double inclinationRate;
        [Tooltip("Средняя долгота L₀, градусы")] public double meanLongitudeDeg;
        [Tooltip("Изменение L, град./стол.")] public double meanLongitudeRate;
        [Tooltip("Долгота перигелия ϖ, градусы")] public double longitudePerihelionDeg;
        [Tooltip("Изменение ϖ, град./стол.")] public double longitudePerihelionRate;
        [Tooltip("Долгота восходящего узла Ω, градусы")] public double longitudeAscendingNodeDeg;
        [Tooltip("Изменение Ω, град./стол.")] public double longitudeAscendingNodeRate;

        [Header("Физические параметры (NASA Planetary Fact Sheet, IAU WGCCRE 2015)")]
        [Tooltip("Сидерический период обращения, сутки (0 — нет орбиты)")] public double siderealPeriodDays;
        [Tooltip("Период вращения, часы; отрицательный — ретроградное вращение")] public double rotationPeriodHours = 24;
        [Tooltip("Наклон оси к плоскости орбиты, градусы (справочно)")] public float axialTiltDeg;
        [Tooltip("Северный полюс вращения: прямое восхождение α, градусы (ICRF)")] public float poleRightAscensionDeg;
        [Tooltip("Северный полюс вращения: склонение δ, градусы (ICRF)")] public float poleDeclinationDeg = 90f;
        [Tooltip("Средний радиус, км")] public double meanRadiusKm;

        [Header("Спутник")]
        [Tooltip("Для спутника — тело, вокруг которого он обращается")]
        public CelestialBodyData parent;
        [Tooltip("Визуальный радиус орбиты спутника вокруг родителя, м (в масштабе системы)")]
        public float satelliteVisualOrbitRadius = 0.07f;

        [Header("Визуал")]
        public Color glowColor = Color.white;
        [Range(0f, 2f)] public float glowIntensity = 0.25f;
        public Color rimColor = new Color(0.5f, 0.7f, 1f);
        [Range(0f, 4f)] public float rimIntensity = 1f;
        public Color orbitColor = new Color(0.5f, 0.7f, 1f, 0.6f);
        [Tooltip("Диаметр тела в режиме фокуса, м")]
        public float focusDiameter = 0.45f;
        [Tooltip("Есть кольца (Сатурн)")]
        public bool hasRings;
        public Texture2D ringTexture;
        [Tooltip("Внутренний и внешний радиус колец в радиусах планеты")]
        public Vector2 ringRadii = new Vector2(1.2f, 2.3f);

        public bool HasOrbit => kind != CelestialBodyKind.Star && semiMajorAxisAU > 0.0;

        /// <summary>
        /// Направление северного полюса в эклиптических координатах Unity (эклиптика = XZ, +Y = северный полюс эклиптики).
        /// Перевод из экваториальных (α, δ) поворотом на наклон эклиптики ε = 23.4393°.
        /// </summary>
        public Vector3 PoleDirectionUnity()
        {
            double a = poleRightAscensionDeg * OrbitMath.Deg2Rad;
            double d = poleDeclinationDeg * OrbitMath.Deg2Rad;
            double xq = System.Math.Cos(d) * System.Math.Cos(a);
            double yq = System.Math.Cos(d) * System.Math.Sin(a);
            double zq = System.Math.Sin(d);
            double eps = OrbitMath.ObliquityJ2000Deg * OrbitMath.Deg2Rad;
            double xe = xq;
            double ye = yq * System.Math.Cos(eps) + zq * System.Math.Sin(eps);
            double ze = -yq * System.Math.Sin(eps) + zq * System.Math.Cos(eps);
            return OrbitMath.EclipticToUnity(xe, ye, ze).normalized;
        }
    }
}
