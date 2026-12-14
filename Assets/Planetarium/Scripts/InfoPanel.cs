using TMPro;
using UnityEngine;

namespace Planetarium
{
    /// <summary>
    /// Инфо-панель (World Space Canvas, 1 единица канваса = 1 мм).
    /// Высота растёт под текст до maxHeight, дальше включается прокрутка стиком.
    /// </summary>
    public class InfoPanel : MonoBehaviour
    {
        public CanvasGroup canvasGroup;
        public RectTransform panel;
        public TMP_Text title;
        public TMP_Text description;
        public RectTransform viewport;
        public RectTransform content;
        public RectTransform scrollTrack;
        public RectTransform scrollHandle;

        [Header("Размеры, мм")]
        public float width = 560f;
        public float headerHeight = 120f;
        public float padding = 36f;
        public float minHeight = 300f;
        public float maxHeight = 620f;

        [Header("Анимация")]
        public float fadeDuration = 0.35f;

        float m_Alpha;
        float m_TargetAlpha;
        float m_ScrollOffset;
        float m_ScrollMax;

        public float WidthMeters => width * transform.lossyScale.x;
        public bool IsVisible => m_TargetAlpha > 0f;

        void Awake()
        {
            SetAlpha(0f);
            gameObject.SetActive(false);
        }

        public void Show(CelestialBodyData data)
        {
            gameObject.SetActive(true);
            title.text = data.displayName;
            description.text = string.IsNullOrWhiteSpace(data.description) ? "Описание будет добавлено" : data.description;

            float contentWidth = width - padding * 2f - 18f;
            content.sizeDelta = new Vector2(contentWidth, content.sizeDelta.y);
            description.ForceMeshUpdate();
            float textHeight = description.GetPreferredValues(description.text, contentWidth, 0f).y + 8f;

            float viewportHeight = Mathf.Min(textHeight, maxHeight - headerHeight - padding * 2f);
            float panelHeight = Mathf.Max(minHeight, headerHeight + viewportHeight + padding * 2f);
            viewportHeight = panelHeight - headerHeight - padding * 2f;

            panel.sizeDelta = new Vector2(width, panelHeight);
            viewport.sizeDelta = new Vector2(contentWidth, viewportHeight);
            content.sizeDelta = new Vector2(contentWidth, textHeight);

            m_ScrollMax = Mathf.Max(0f, textHeight - viewportHeight);
            m_ScrollOffset = 0f;
            if (scrollTrack != null)
            {
                scrollTrack.gameObject.SetActive(m_ScrollMax > 1f);
                scrollTrack.sizeDelta = new Vector2(scrollTrack.sizeDelta.x, viewportHeight);
            }
            ApplyScroll();

            m_TargetAlpha = 1f;
        }

        public void Hide() => m_TargetAlpha = 0f;

        /// <summary>Прокрутка в миллиметрах (положительное значение — вниз по тексту).</summary>
        public void Scroll(float deltaMm)
        {
            if (m_ScrollMax <= 0f) return;
            m_ScrollOffset = Mathf.Clamp(m_ScrollOffset + deltaMm, 0f, m_ScrollMax);
            ApplyScroll();
        }

        void ApplyScroll()
        {
            content.anchoredPosition = new Vector2(0f, m_ScrollOffset);
            if (scrollHandle != null && scrollTrack != null && m_ScrollMax > 0f)
            {
                float trackH = scrollTrack.sizeDelta.y;
                float handleH = Mathf.Max(40f, trackH * trackH / (trackH + m_ScrollMax));
                scrollHandle.sizeDelta = new Vector2(scrollHandle.sizeDelta.x, handleH);
                scrollHandle.anchoredPosition = new Vector2(0f, -(trackH - handleH) * (m_ScrollOffset / m_ScrollMax));
            }
        }

        void Update()
        {
            if (Mathf.Approximately(m_Alpha, m_TargetAlpha))
            {
                if (m_TargetAlpha <= 0f) gameObject.SetActive(false);
                return;
            }
            m_Alpha = Mathf.MoveTowards(m_Alpha, m_TargetAlpha, Time.unscaledDeltaTime / fadeDuration);
            SetAlpha(m_Alpha);
        }

        void SetAlpha(float a)
        {
            m_Alpha = a;
            if (canvasGroup != null) canvasGroup.alpha = a;
            // Лёгкое «выплывание»: масштаб 0.92 → 1
            float e = a * a * (3f - 2f * a);
            panel.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, e);
        }
    }
}
