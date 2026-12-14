using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Planetarium
{
    /// <summary>
    /// Тело в сцене. Иерархия (собирается Editor-скриптом):
    ///   Body (позиция на орбите, коллайдер, XRSimpleInteractable)
    ///     └ Manip (вращение рукой в режиме фокуса)
    ///         └ Tilt (наклон оси: +Y → северный полюс)
    ///             ├ Spin (вращение вокруг оси) └ Mesh
    ///             └ Rings (Сатурн, не вращаются вместе с телом)
    /// </summary>
    public class CelestialBody : MonoBehaviour
    {
        static readonly int s_FadeId = Shader.PropertyToID("_Fade");
        static readonly int s_HighlightId = Shader.PropertyToID("_Highlight");
        static readonly int s_DimId = Shader.PropertyToID("_Dim");
        static readonly int s_FocusLightId = Shader.PropertyToID("_FocusLight");
        static readonly int s_FocusLightDirId = Shader.PropertyToID("_FocusLightDir");

        public CelestialBodyData data;
        [Tooltip("Родительское тело для спутника (Луна → Земля)")]
        public CelestialBody parentBody;

        [Header("Иерархия")]
        public Transform manipPivot;
        public Transform tiltPivot;
        public Transform spinPivot;
        public Renderer bodyRenderer;
        public Renderer ringRenderer;
        public Renderer haloRenderer;
        public SphereCollider hitCollider;
        public XRSimpleInteractable interactable;
        public Transform labelAnchor;
        public OrbitLine orbitLine;

        [Header("Масштаб (заполняет SolarSystemRoot)")]
        [Tooltip("Визуальный радиус в локальных единицах системы, м")]
        public float visualRadius = 0.03f;
        [Tooltip("Множитель а.е. → метры для этой орбиты (сжатие расстояний)")]
        public float orbitScale = 1f;

        /// <summary>Позиция тела на орбите в локальных координатах контейнера тел.</summary>
        public Vector3 OrbitalLocalPosition { get; private set; }

        /// <summary>Тело «оторвано» от орбиты (летит к пользователю или находится в фокусе).</summary>
        public bool IsDetached { get; set; }

        /// <summary>Дополнительный угол вращения, накопленный в режиме фокуса (сохраняется, чтобы не было скачка).</summary>
        public float extraSpinDeg;

        /// <summary>Множитель масштаба тела (1 — обычный, в фокусе больше).</summary>
        public float ScaleMultiplier
        {
            get => transform.localScale.x;
            set => transform.localScale = new Vector3(value, value, value);
        }

        MaterialPropertyBlock m_Block;
        float m_Fade = 1f, m_Highlight, m_Dim, m_FocusLight;
        Vector3 m_FocusLightDir = Vector3.forward;
        bool m_BlockDirty = true;

        void Awake()
        {
            m_Block = new MaterialPropertyBlock();
            ApplyBlock();
        }

        /// <summary>Вычисляет положение на орбите на момент T (юлианские столетия от J2000).</summary>
        public void UpdateOrbit(double T)
        {
            if (data == null || !data.HasOrbit)
            {
                OrbitalLocalPosition = Vector3.zero;
            }
            else
            {
                Vector3 au = OrbitMath.PositionAU(data, T);
                Vector3 local = au * orbitScale;
                if (parentBody != null)
                    local += parentBody.OrbitalLocalPosition;
                OrbitalLocalPosition = local;
            }

            if (!IsDetached)
                transform.localPosition = OrbitalLocalPosition;
        }

        /// <summary>
        /// Визуальная скорость вращения, град/с: сжатие реальной скорости ω ∝ (24 ч / |P|)^0.5,
        /// чтобы и Юпитер (10 ч), и Венера (5832 ч) вращались заметно, но без мельтешения.
        /// Знак: положительный — прямое вращение (против часовой стрелки, если смотреть с северного полюса).
        /// </summary>
        public float VisualSpinRateDegPerSec(float baseRate, float exponent)
        {
            if (data == null || Mathf.Approximately((float)data.rotationPeriodHours, 0f)) return 0f;
            double p = data.rotationPeriodHours;
            float rate = baseRate * Mathf.Pow((float)(24.0 / System.Math.Abs(p)), exponent);
            return p < 0 ? -rate : rate;
        }

        /// <summary>Поворот вокруг оси. В Unity (левосторонняя система) прямое вращение — отрицательный угол вокруг +Y.</summary>
        public void UpdateSpin(double T, double simSeconds, float baseRate, float exponent)
        {
            if (spinPivot == null) return;
            double angle;
            if (data != null && data.kind == CelestialBodyKind.Moon && parentBody != null)
            {
                // Приливный захват: Луна всегда обращена к Земле одной стороной —
                // поворот вокруг оси равен средней долготе на орбите
                angle = data.meanLongitudeDeg + data.meanLongitudeRate * T + extraSpinDeg;
            }
            else angle = VisualSpinRateDegPerSec(baseRate, exponent) * simSeconds + extraSpinDeg;
            angle %= 360.0;
            spinPivot.localRotation = Quaternion.AngleAxis(-(float)angle, Vector3.up);
        }

        public void SetFade(float fade)
        {
            if (Mathf.Approximately(fade, m_Fade)) return;
            m_Fade = fade;
            m_BlockDirty = true;
        }

        public void SetHighlight(float highlight)
        {
            if (Mathf.Approximately(highlight, m_Highlight)) return;
            m_Highlight = highlight;
            m_BlockDirty = true;
        }

        /// <summary>Приглушение яркости (для Солнца в режиме фокуса, чтобы не слепило).</summary>
        public void SetDim(float dim)
        {
            if (Mathf.Approximately(dim, m_Dim)) return;
            m_Dim = dim;
            m_BlockDirty = true;
        }

        /// <summary>В фокусе свет падает не от Солнца, а сверху-сбоку от пользователя: иначе видна ночная сторона.</summary>
        public void SetFocusLight(float weight, Vector3 worldDir)
        {
            if (Mathf.Approximately(weight, m_FocusLight) && worldDir == m_FocusLightDir) return;
            m_FocusLight = weight;
            m_FocusLightDir = worldDir;
            m_BlockDirty = true;
        }

        void LateUpdate()
        {
            if (m_BlockDirty) ApplyBlock();
        }

        /// <summary>Немедленно применить параметры материала (для превью в редакторе).</summary>
        public void ForceApply() => ApplyBlock();

        void ApplyBlock()
        {
            if (m_Block == null) m_Block = new MaterialPropertyBlock();
            m_BlockDirty = false;
            m_Block.Clear();
            m_Block.SetFloat(s_FadeId, m_Fade);
            m_Block.SetFloat(s_HighlightId, m_Highlight);
            m_Block.SetFloat(s_DimId, m_Dim);
            m_Block.SetFloat(s_FocusLightId, m_FocusLight);
            m_Block.SetVector(s_FocusLightDirId, m_FocusLightDir);
            if (bodyRenderer != null) bodyRenderer.SetPropertyBlock(m_Block);
            if (ringRenderer != null) ringRenderer.SetPropertyBlock(m_Block);
            if (haloRenderer != null) haloRenderer.SetPropertyBlock(m_Block);
        }

        /// <summary>Мировой радиус тела с учётом масштаба системы и множителя фокуса.</summary>
        public float WorldRadius => visualRadius * transform.lossyScale.x;
    }
}
