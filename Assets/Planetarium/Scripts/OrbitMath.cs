using System;
using UnityEngine;

namespace Planetarium
{
    /// <summary>
    /// Кеплерова орбитальная механика по методике JPL "Approximate Positions of the Planets" (E. M. Standish).
    /// Все вычисления в double: юлианская дата требует ~15 значащих цифр.
    /// </summary>
    public static class OrbitMath
    {
        public const double Deg2Rad = Math.PI / 180.0;
        public const double Rad2Deg = 180.0 / Math.PI;
        public const double J2000 = 2451545.0;
        public const double DaysPerCentury = 36525.0;
        public const double ObliquityJ2000Deg = 23.43928;

        /// <summary>Юлианская дата для момента UTC (разницей UTC/TDB ~70 с пренебрегаем).</summary>
        public static double JulianDate(DateTime utc)
        {
            // Эпоха Unix 1970-01-01T00:00Z = JD 2440587.5
            var unixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return 2440587.5 + (utc - unixEpoch).TotalDays;
        }

        /// <summary>Юлианские столетия от J2000.</summary>
        public static double CenturiesSinceJ2000(double jd) => (jd - J2000) / DaysPerCentury;

        /// <summary>Приведение угла к диапазону [-180°, 180°).</summary>
        public static double NormalizeDeg180(double deg)
        {
            deg %= 360.0;
            if (deg >= 180.0) deg -= 360.0;
            if (deg < -180.0) deg += 360.0;
            return deg;
        }

        /// <summary>
        /// Решение уравнения Кеплера M = E − e·sin E методом Ньютона.
        /// M и результат в радианах. Начальное приближение E₀ = M + e·sin M (хорошо сходится при e &lt; 0.3).
        /// </summary>
        public static double SolveKepler(double meanAnomalyRad, double e, int iterations = 6)
        {
            double E = meanAnomalyRad + e * Math.Sin(meanAnomalyRad);
            for (int k = 0; k < iterations; k++)
            {
                // f(E) = E − e sin E − M,  f'(E) = 1 − e cos E
                double dE = (E - e * Math.Sin(E) - meanAnomalyRad) / (1.0 - e * Math.Cos(E));
                E -= dE;
                if (Math.Abs(dE) < 1e-12) break;
            }
            return E;
        }

        /// <summary>Перевод правосторонних эклиптических координат (x к точке весны, z к северному полюсу эклиптики)
        /// в левостороннюю систему Unity: эклиптика = плоскость XZ, северный полюс = +Y.</summary>
        public static Vector3 EclipticToUnity(double x, double y, double z) => new Vector3((float)x, (float)z, (float)y);

        /// <summary>Элементы орбиты на момент T (столетия от J2000).</summary>
        public struct Elements
        {
            public double a, e, iRad, omegaRad /* аргумент перигелия ω */, nodeRad /* Ω */, meanAnomalyRad;
        }

        public static Elements ElementsAt(CelestialBodyData d, double T)
        {
            double a = d.semiMajorAxisAU + d.semiMajorAxisRate * T;
            double e = d.eccentricity + d.eccentricityRate * T;
            double I = d.inclinationDeg + d.inclinationRate * T;
            double L = d.meanLongitudeDeg + d.meanLongitudeRate * T;
            double varpi = d.longitudePerihelionDeg + d.longitudePerihelionRate * T;
            double node = d.longitudeAscendingNodeDeg + d.longitudeAscendingNodeRate * T;

            // ω = ϖ − Ω (аргумент перигелия), M = L − ϖ (средняя аномалия)
            double omega = varpi - node;
            double M = NormalizeDeg180(L - varpi);

            return new Elements
            {
                a = a,
                e = e,
                iRad = I * Deg2Rad,
                omegaRad = omega * Deg2Rad,
                nodeRad = node * Deg2Rad,
                meanAnomalyRad = M * Deg2Rad
            };
        }

        /// <summary>
        /// Координаты в плоскости орбиты (x′ — к перигелию) по эксцентрической аномалии E.
        /// r = a(1 − e cos E); x′ = a(cos E − e); y′ = a√(1−e²) sin E.
        /// </summary>
        public static void OrbitalPlane(double a, double e, double E, out double xp, out double yp)
        {
            xp = a * (Math.Cos(E) - e);
            yp = a * Math.Sqrt(1.0 - e * e) * Math.Sin(E);
        }

        /// <summary>
        /// Поворот из плоскости орбиты в эклиптику: R_z(Ω)·R_x(i)·R_z(ω).
        /// </summary>
        public static void OrbitalToEcliptic(in Elements el, double xp, double yp, out double x, out double y, out double z)
        {
            double cw = Math.Cos(el.omegaRad), sw = Math.Sin(el.omegaRad);
            double cO = Math.Cos(el.nodeRad), sO = Math.Sin(el.nodeRad);
            double ci = Math.Cos(el.iRad), si = Math.Sin(el.iRad);

            x = (cw * cO - sw * sO * ci) * xp + (-sw * cO - cw * sO * ci) * yp;
            y = (cw * sO + sw * cO * ci) * xp + (-sw * sO + cw * cO * ci) * yp;
            z = (sw * si) * xp + (cw * si) * yp;
        }

        /// <summary>Гелиоцентрическая (или геоцентрическая для спутника) позиция, а.е., в осях Unity.</summary>
        public static Vector3 PositionAU(CelestialBodyData d, double T)
        {
            var el = ElementsAt(d, T);
            double E = SolveKepler(el.meanAnomalyRad, el.e);
            OrbitalPlane(el.a, el.e, E, out double xp, out double yp);
            OrbitalToEcliptic(el, xp, yp, out double x, out double y, out double z);
            return EclipticToUnity(x, y, z);
        }

        /// <summary>
        /// Визуальное сжатие расстояний: каждая орбита масштабируется целиком множителем k·a^(p−1),
        /// поэтому большая полуось становится k·a^p, а форма эллипса (эксцентриситет) и положение
        /// Солнца в фокусе сохраняются точно. Порядок планет сохраняется, т.к. k·a^p монотонна.
        /// </summary>
        public static float OrbitScale(double aAU, float k, float p)
        {
            if (aAU <= 0) return 0f;
            return (float)(k * Math.Pow(aAU, p - 1.0));
        }

        /// <summary>Визуальный радиус тела: size = s · R^q (R в радиусах Земли), не меньше минимума.</summary>
        public static float VisualRadius(double radiusKm, float s, float q, float minRadius)
        {
            double rEarth = radiusKm / 6371.0;
            float r = (float)(0.5 * s * Math.Pow(rEarth, q));
            return Mathf.Max(r, minRadius);
        }
    }
}
