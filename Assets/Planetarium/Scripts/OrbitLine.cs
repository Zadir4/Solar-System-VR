using UnityEngine;

namespace Planetarium
{
    /// <summary>
    /// Линия орбиты по реальному эллипсу с наклонением. Точки берутся равномерно по эксцентрической
    /// аномалии E (у перигелия они плотнее, линия гладкая). Сжатие то же, что у тела, поэтому тело
    /// всегда лежит точно на линии.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class OrbitLine : MonoBehaviour
    {
        static readonly int s_FadeId = Shader.PropertyToID("_Fade");
        static readonly int s_ColorId = Shader.PropertyToID("_Color");

        public CelestialBodyData data;
        [Tooltip("Для спутника: тело, вокруг которого строится орбита (линия следует за ним)")]
        public CelestialBody followBody;
        [Min(16)] public int segments = 256;
        [Tooltip("Ширина линии, м")]
        public float width = 0.006f;
        [Tooltip("Множитель непрозрачности линии")]
        [Range(0f, 1f)] public float opacity = 1f;

        LineRenderer m_Line;
        MaterialPropertyBlock m_Block;
        Vector3[] m_Points;
        float m_Fade = 1f;

        void Awake()
        {
            m_Line = GetComponent<LineRenderer>();
            m_Block = new MaterialPropertyBlock();
            m_Points = new Vector3[Mathf.Max(16, segments)];
        }

        /// <summary>Строит линию на момент T. Элементы меняются за века, поэтому достаточно одного раза при старте.</summary>
        public void Build(double T, float orbitScale)
        {
            if (data == null) return;
            if (m_Line == null) Awake();

            var el = OrbitMath.ElementsAt(data, T);
            int n = m_Points.Length;
            for (int k = 0; k < n; k++)
            {
                double E = 2.0 * System.Math.PI * k / n;
                OrbitMath.OrbitalPlane(el.a, el.e, E, out double xp, out double yp);
                OrbitMath.OrbitalToEcliptic(el, xp, yp, out double x, out double y, out double z);
                m_Points[k] = OrbitMath.EclipticToUnity(x, y, z) * orbitScale;
            }

            m_Line.useWorldSpace = false;
            m_Line.loop = true;
            m_Line.positionCount = n;
            m_Line.SetPositions(m_Points);
            m_Line.widthMultiplier = width;
            m_Line.textureMode = LineTextureMode.Stretch;
            m_Line.alignment = LineAlignment.View;
            m_Line.numCapVertices = 0;
            m_Line.numCornerVertices = 0;
            m_Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Line.receiveShadows = false;
            ApplyBlock();
        }

        public void SetFade(float fade)
        {
            if (Mathf.Approximately(fade, m_Fade)) return;
            m_Fade = fade;
            ApplyBlock();
        }

        void ApplyBlock()
        {
            if (m_Line == null) return;
            m_Block.Clear();
            m_Block.SetFloat(s_FadeId, m_Fade);
            if (data != null)
            {
                Color c = data.orbitColor;
                c.a *= opacity;
                m_Block.SetColor(s_ColorId, c);
            }
            m_Line.SetPropertyBlock(m_Block);
        }

        void LateUpdate()
        {
            // Орбита спутника центрирована на орбитальной позиции родителя (а не на его текущей
            // позиции: в режиме фокуса родитель может улететь к пользователю).
            if (followBody != null)
                transform.localPosition = followBody.OrbitalLocalPosition;
        }
    }
}
