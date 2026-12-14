using System;
using UnityEngine;

namespace Planetarium
{
    /// <summary>
    /// Общие часы симуляции. Хранят юлианскую дату в double.
    /// Пауза плавно замедляет ход часов и не трогает Time.timeScale, поэтому UI, анимации и звук работают и во время паузы.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class SimulationClock : MonoBehaviour
    {
        [Tooltip("Сколько суток симуляции проходит за секунду. 6.09 ≈ один земной год за 60 с.")]
        [Min(0f)] public float daysPerSecond = 365.25f / 60f;

        [Tooltip("Стартовать с текущей системной даты устройства (UTC)")]
        public bool startFromSystemDate = true;

        [Tooltip("Дата старта, если не используется системная (формат ISO 8601, UTC)")]
        public string fixedStartDateUtc = "2026-01-01T00:00:00Z";

        [Tooltip("Время плавного замирания/разгона часов, с")]
        [Min(0.01f)] public float pauseBlendTime = 0.35f;

        double m_JulianDate;
        double m_SimSeconds;
        float m_RateFactor = 1f;
        float m_TargetRate = 1f;
        bool m_Initialized;

        /// <summary>Текущая юлианская дата симуляции.</summary>
        public double JulianDate
        {
            get
            {
                if (!m_Initialized) Initialize();
                return m_JulianDate;
            }
        }

        /// <summary>Юлианские столетия от J2000.</summary>
        public double Centuries => OrbitMath.CenturiesSinceJ2000(JulianDate);

        /// <summary>
        /// «Секунды симуляции»: реальные секунды с учётом паузы. Используются для визуального
        /// вращения тел вокруг оси, чтобы оно замирало вместе с орбитами.
        /// </summary>
        public double SimSeconds => m_SimSeconds;

        public bool IsPaused => m_TargetRate <= 0f;

        /// <summary>Текущий множитель хода (0..1) с учётом плавного замирания.</summary>
        public float RateFactor => m_RateFactor;

        void Awake() => Initialize();

        public void Initialize()
        {
            if (m_Initialized) return;
            m_Initialized = true;
            DateTime start = DateTime.UtcNow;
            if (!startFromSystemDate &&
                DateTime.TryParse(fixedStartDateUtc, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
                start = parsed;
            m_JulianDate = OrbitMath.JulianDate(start);
        }

        public void SetPaused(bool paused) => m_TargetRate = paused ? 0f : 1f;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            m_RateFactor = Mathf.MoveTowards(m_RateFactor, m_TargetRate, dt / pauseBlendTime);
            // Сглаженный (smoothstep) профиль скорости — без рывка при замирании
            float eased = m_RateFactor * m_RateFactor * (3f - 2f * m_RateFactor);
            m_JulianDate += (double)daysPerSecond * eased * dt;
            m_SimSeconds += (double)eased * dt;
        }
    }
}
