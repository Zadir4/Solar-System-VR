using UnityEngine;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Справочные данные тел.
    ///
    /// Источники:
    ///  • Орбитальные элементы планет и их вековые изменения: E. M. Standish, JPL/Caltech,
    ///    "Keplerian Elements for Approximate Positions of the Major Planets", Table 1 (1800–2050 AD),
    ///    https://ssd.jpl.nasa.gov/planets/approx_pos.html . Для Земли — барицентр Земля–Луна (EM Bary).
    ///  • Луна: средние элементы по J. Meeus, "Astronomical Algorithms", 2nd ed., гл. 47
    ///    (L′ = 218.3164477° + 481267.88123421°·T, Ω = 125.0445479° − 1934.1362891°·T,
    ///    ϖ = L′ − M′ = 83.3532465° + 4069.0137287°·T), a = 384 400 км, e = 0.0549, i = 5.145°.
    ///  • Радиусы, сидерические периоды, периоды вращения, наклон оси: NASA GSFC Planetary Fact Sheet
    ///    (https://nssdc.gsfc.nasa.gov/planetary/factsheet/), Sun Fact Sheet, Moon Fact Sheet.
    ///  • Направления северных полюсов вращения (α, δ ICRF, J2000): IAU WGCCRE 2015
    ///    (Archinal et al., Celest. Mech. Dyn. Astron. 130:22, 2018).
    /// </summary>
    public static class CelestialCatalog
    {
        public struct Entry
        {
            public string id, nameRu, nodeName;
            public CelestialBodyKind kind;
            public int order;
            // a, e, I, L, ϖ, Ω и скорости за столетие
            public double a, aDot, e, eDot, i, iDot, L, LDot, w, wDot, node, nodeDot;
            public double periodDays, rotationHours, radiusKm;
            public float tilt, poleRa, poleDec;
            public Color rim, orbit;
            public float glow, rimIntensity, focusDiameter;
            public string parentId;
        }

        static Entry E(string id, string nameRu, string node, CelestialBodyKind kind, int order) =>
            new Entry { id = id, nameRu = nameRu, nodeName = node, kind = kind, order = order, glow = 0.25f, rimIntensity = 1f, focusDiameter = 0.45f };

        public static Entry[] All()
        {
            var list = new System.Collections.Generic.List<Entry>();

            var sun = E("sun", "Солнце", "солнце", CelestialBodyKind.Star, 0);
            sun.radiusKm = 695700; sun.rotationHours = 609.12; sun.tilt = 7.25f; sun.poleRa = 286.13f; sun.poleDec = 63.87f;
            sun.rim = new Color(1f, 0.65f, 0.25f); sun.orbit = Color.clear; sun.glow = 1.6f; sun.focusDiameter = 0.5f;
            list.Add(sun);

            var me = E("mercury", "Меркурий", "меркурий", CelestialBodyKind.Planet, 1);
            Kepler(ref me, 0.38709927, 0.00000037, 0.20563593, 0.00001906, 7.00497902, -0.00594749,
                252.25032350, 149472.67411175, 77.45779628, 0.16047689, 48.33076593, -0.12534081);
            me.periodDays = 87.969; me.rotationHours = 1407.6; me.radiusKm = 2439.7; me.tilt = 0.034f; me.poleRa = 281.0103f; me.poleDec = 61.4155f;
            me.rim = new Color(0.85f, 0.8f, 0.75f); me.orbit = new Color(0.75f, 0.72f, 0.7f, 0.55f); me.glow = 0.3f;
            list.Add(me);

            var ve = E("venus", "Венера", "венера", CelestialBodyKind.Planet, 2);
            Kepler(ref ve, 0.72333566, 0.00000390, 0.00677672, -0.00004107, 3.39467605, -0.00078890,
                181.97909950, 58517.81538729, 131.60246718, 0.00268329, 76.67984255, -0.27769418);
            ve.periodDays = 224.701; ve.rotationHours = -5832.6; ve.radiusKm = 6051.8; ve.tilt = 177.4f; ve.poleRa = 272.76f; ve.poleDec = 67.16f;
            ve.rim = new Color(1f, 0.85f, 0.55f); ve.orbit = new Color(0.95f, 0.8f, 0.5f, 0.55f); ve.glow = 0.18f;
            list.Add(ve);

            var ea = E("earth", "Земля", "земля", CelestialBodyKind.Planet, 3);
            Kepler(ref ea, 1.00000261, 0.00000562, 0.01671123, -0.00004392, -0.00001531, -0.01294668,
                100.46457166, 35999.37244981, 102.93768193, 0.32327364, 0.0, 0.0);
            ea.periodDays = 365.256; ea.rotationHours = 23.9345; ea.radiusKm = 6371.0; ea.tilt = 23.44f; ea.poleRa = 0f; ea.poleDec = 90f;
            ea.rim = new Color(0.35f, 0.65f, 1f); ea.orbit = new Color(0.35f, 0.62f, 1f, 0.6f); ea.rimIntensity = 1.4f;
            list.Add(ea);

            var mo = E("moon", "Луна", "луна", CelestialBodyKind.Moon, 4);
            // Геоцентрические элементы, а.е. (384 400 км = 0.00256955529 а.е.)
            Kepler(ref mo, 0.00256955529, 0.0, 0.0549, 0.0, 5.145, 0.0,
                218.3164477, 481267.88123421, 83.3532465, 4069.0137287, 125.0445479, -1934.1362891);
            mo.periodDays = 27.321661; mo.rotationHours = 655.72; mo.radiusKm = 1737.4; mo.tilt = 6.68f; mo.poleRa = 269.9949f; mo.poleDec = 66.5392f;
            mo.rim = new Color(0.8f, 0.82f, 0.9f); mo.orbit = new Color(0.65f, 0.65f, 0.75f, 0.45f); mo.parentId = "earth"; mo.glow = 0.3f;
            list.Add(mo);

            var ma = E("mars", "Марс", "марс", CelestialBodyKind.Planet, 5);
            Kepler(ref ma, 1.52371034, 0.00001847, 0.09339410, 0.00007882, 1.84969142, -0.00813131,
                -4.55343205, 19140.30268499, -23.94362959, 0.44441088, 49.55953891, -0.29257343);
            ma.periodDays = 686.980; ma.rotationHours = 24.6229; ma.radiusKm = 3389.5; ma.tilt = 25.19f; ma.poleRa = 317.269f; ma.poleDec = 54.432f;
            ma.rim = new Color(1f, 0.5f, 0.3f); ma.orbit = new Color(1f, 0.45f, 0.3f, 0.55f);
            list.Add(ma);

            var ju = E("jupiter", "Юпитер", "юпитер", CelestialBodyKind.Planet, 6);
            Kepler(ref ju, 5.20288700, -0.00011607, 0.04838624, -0.00013253, 1.30439695, -0.00183714,
                34.39644051, 3034.74612775, 14.72847983, 0.21252668, 100.47390909, 0.20469106);
            ju.periodDays = 4332.589; ju.rotationHours = 9.9250; ju.radiusKm = 69911; ju.tilt = 3.13f; ju.poleRa = 268.057f; ju.poleDec = 64.495f;
            ju.rim = new Color(1f, 0.8f, 0.6f); ju.orbit = new Color(0.95f, 0.75f, 0.55f, 0.55f);
            list.Add(ju);

            var sa = E("saturn", "Сатурн", "сатурн", CelestialBodyKind.Planet, 7);
            Kepler(ref sa, 9.53667594, -0.00125060, 0.05386179, -0.00050991, 2.48599187, 0.00193609,
                49.95424423, 1222.49362201, 92.59887831, -0.41897216, 113.66242448, -0.28867794);
            sa.periodDays = 10759.22; sa.rotationHours = 10.656; sa.radiusKm = 58232; sa.tilt = 26.73f; sa.poleRa = 40.589f; sa.poleDec = 83.537f;
            sa.rim = new Color(1f, 0.9f, 0.65f); sa.orbit = new Color(0.95f, 0.85f, 0.55f, 0.55f); sa.focusDiameter = 0.3f; sa.glow = 0.15f;
            list.Add(sa);

            var ur = E("uranus", "Уран", "уран", CelestialBodyKind.Planet, 8);
            Kepler(ref ur, 19.18916464, -0.00196176, 0.04725744, -0.00004397, 0.77263783, -0.00242939,
                313.23810451, 428.48202785, 170.95427630, 0.40805281, 74.01692503, 0.04240589);
            ur.periodDays = 30685.4; ur.rotationHours = -17.24; ur.radiusKm = 25362; ur.tilt = 97.77f; ur.poleRa = 257.311f; ur.poleDec = -15.175f;
            ur.rim = new Color(0.55f, 0.9f, 1f); ur.orbit = new Color(0.5f, 0.85f, 0.95f, 0.55f); ur.rimIntensity = 1.3f;
            list.Add(ur);

            var ne = E("neptune", "Нептун", "нептун", CelestialBodyKind.Planet, 9);
            Kepler(ref ne, 30.06992276, 0.00026291, 0.00859048, 0.00005105, 1.77004347, 0.00035372,
                -55.12002969, 218.45945325, 44.96476227, -0.32241464, 131.78422574, -0.00508664);
            ne.periodDays = 60189.0; ne.rotationHours = 16.11; ne.radiusKm = 24622; ne.tilt = 28.32f; ne.poleRa = 299.36f; ne.poleDec = 43.46f;
            ne.rim = new Color(0.4f, 0.55f, 1f); ne.orbit = new Color(0.35f, 0.45f, 1f, 0.6f); ne.rimIntensity = 1.4f;
            list.Add(ne);

            return list.ToArray();
        }

        static void Kepler(ref Entry x, double a, double aDot, double e, double eDot, double i, double iDot,
            double L, double LDot, double w, double wDot, double node, double nodeDot)
        {
            x.a = a; x.aDot = aDot; x.e = e; x.eDot = eDot; x.i = i; x.iDot = iDot;
            x.L = L; x.LDot = LDot; x.w = w; x.wDot = wDot; x.node = node; x.nodeDot = nodeDot;
        }
    }
}
