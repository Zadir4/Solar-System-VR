using TMPro;
using UnityEngine;

namespace Planetarium
{
    /// <summary>
    /// Подпись-название над наведённым телом. Billboard к камере; позиция сглаживается,
    /// поворот считается от направления на камеру с фиксированным «вверх», поэтому подпись не дрожит.
    /// </summary>
    public class HoverLabel : MonoBehaviour
    {
        public CanvasGroup canvasGroup;
        public TMP_Text text;
        public RectTransform background;
        public Transform head;
        public float fadeDuration = 0.15f;
        public float followSharpness = 18f;
        [Tooltip("Расстояние, на котором подпись имеет номинальный размер; дальше она растёт — угловой размер постоянный")]
        public float referenceDistance = 1.5f;
        public float baseScale = 0.001f;
        [Tooltip("Горизонтальные поля подложки, мм")]
        public float horizontalPadding = 28f;

        Transform m_Anchor;
        float m_Alpha;
        float m_Target;

        void Awake()
        {
            canvasGroup.alpha = 0f;
        }

        public void Show(string label, Transform anchor)
        {
            bool snap = m_Alpha <= 0.01f || m_Anchor == null;
            if (text.text != label)
            {
                text.text = label;
                float w = text.GetPreferredValues(label).x;
                if (background != null)
                    background.sizeDelta = new Vector2(w + horizontalPadding * 2f, background.sizeDelta.y);
            }
            m_Anchor = anchor;
            m_Target = 1f;
            if (snap && anchor != null) transform.position = anchor.position;
        }

        public void Hide() => m_Target = 0f;

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            if (!Mathf.Approximately(m_Alpha, m_Target))
            {
                m_Alpha = Mathf.MoveTowards(m_Alpha, m_Target, dt / fadeDuration);
                canvasGroup.alpha = m_Alpha;
            }
            if (m_Alpha <= 0f || m_Anchor == null || head == null) return;

            Vector3 target = m_Anchor.position;
            transform.position = Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-followSharpness * dt));
            Vector3 toLabel = transform.position - head.position;
            if (toLabel.sqrMagnitude > 1e-6f)
                transform.rotation = Quaternion.LookRotation(toLabel, Vector3.up);
            float k = Mathf.Max(1f, toLabel.magnitude / referenceDistance);
            transform.localScale = Vector3.one * (baseScale * k);
        }
    }
}
