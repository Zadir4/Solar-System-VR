using TMPro;
using UnityEngine;

namespace Planetarium
{
    /// <summary>
    /// Обучение: несколько страниц с подсказками по управлению.
    /// Открывается автоматически при первом запуске и по кнопке меню (☰) левого контроллера.
    /// Курок — следующая страница, на последней — закрыть. Состояние «просмотрено» хранится в PlayerPrefs.
    /// </summary>
    public class TutorialPanel : MonoBehaviour
    {
        const string k_PrefKey = "Planetarium.TutorialSeen";

        public struct Page
        {
            public string title;
            public string body;
            public Page(string title, string body) { this.title = title; this.body = body; }
        }

        /// <summary>Тексты страниц (используются и при сборке шрифта, чтобы все символы попали в атлас).</summary>
        public static readonly Page[] Pages =
        {
            new Page("Добро пожаловать в планетарий",
                "Перед вами Солнечная система. Планеты движутся по настоящим орбитам, " +
                "а один земной год проходит примерно за минуту."),
            new Page("Выбор планеты",
                "Наведите луч любого контроллера на планету — появится её название.\n" +
                "Нажмите курок, чтобы приблизить планету и прочитать о ней."),
            new Page("Изучение планеты",
                "Зажмите боковую кнопку (grip) и двигайте контроллер, чтобы вращать планету.\n" +
                "Стик влево-вправо тоже вращает её, вверх-вниз — прокручивает описание."),
            new Page("Возврат к системе",
                "Нажмите курок ещё раз — планета вернётся на свою орбиту, и время снова пойдёт."),
            new Page("Удобство",
                "Кнопка B или Y ставит Солнечную систему прямо перед вами.\n" +
                "Кнопка меню (три полоски) на левом контроллере снова открывает это обучение."),
        };

        public const string FooterNext = "Курок — далее   ·   Меню — закрыть";
        public const string FooterLast = "Курок — начать";

        public CanvasGroup canvasGroup;
        public RectTransform panel;
        public TMP_Text title;
        public TMP_Text body;
        public TMP_Text footer;
        public TMP_Text pageIndicator;
        public float fadeDuration = 0.3f;
        [Tooltip("Расстояние от глаз до панели, м")]
        public float distance = 1.35f;
        [Tooltip("Смещение панели по высоте относительно глаз, м")]
        public float heightOffset = -0.08f;
        [Tooltip("Показывать при каждом запуске (для отладки)")]
        public bool alwaysShowOnStart;

        int m_Page;
        float m_Alpha;
        float m_Target;
        bool m_Open;

        public bool IsOpen => m_Open;
        public bool ShouldAutoOpen => alwaysShowOnStart || PlayerPrefs.GetInt(k_PrefKey, 0) == 0;

        void Awake()
        {
            SetAlpha(0f);
            gameObject.SetActive(false);
        }

        public void Open(Transform head)
        {
            gameObject.SetActive(true);
            m_Open = true;
            m_Page = 0;
            ApplyPage();

            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            Vector3 pos = head.position + fwd * distance + Vector3.up * heightOffset;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - head.position, Vector3.up));
            m_Target = 1f;
        }

        /// <summary>Следующая страница. Возвращает false, если страницы закончились (панель нужно закрыть).</summary>
        public bool Next()
        {
            if (m_Page >= Pages.Length - 1) return false;
            m_Page++;
            ApplyPage();
            return true;
        }

        public void Close()
        {
            if (!m_Open) return;
            m_Open = false;
            m_Target = 0f;
            PlayerPrefs.SetInt(k_PrefKey, 1);
            PlayerPrefs.Save();
        }

        void ApplyPage()
        {
            var p = Pages[m_Page];
            title.text = p.title;
            body.text = p.body;
            bool last = m_Page == Pages.Length - 1;
            if (footer != null) footer.text = last ? FooterLast : FooterNext;
            if (pageIndicator != null) pageIndicator.text = $"{m_Page + 1} / {Pages.Length}";
        }

        void Update()
        {
            if (Mathf.Approximately(m_Alpha, m_Target))
            {
                if (!m_Open && m_Alpha <= 0f) gameObject.SetActive(false);
                return;
            }
            SetAlpha(Mathf.MoveTowards(m_Alpha, m_Target, Time.unscaledDeltaTime / fadeDuration));
        }

        void SetAlpha(float a)
        {
            m_Alpha = a;
            if (canvasGroup != null) canvasGroup.alpha = a;
            float e = a * a * (3f - 2f * a);
            if (panel != null) panel.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, e);
        }
    }
}
