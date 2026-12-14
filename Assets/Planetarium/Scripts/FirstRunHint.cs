using UnityEngine;

namespace Planetarium
{
    /// <summary>
    /// Подсказка при первом запуске: «Наведите луч на планету и нажмите курок».
    /// Исчезает после первого выбора; факт показа хранится в PlayerPrefs.
    /// </summary>
    public class FirstRunHint : MonoBehaviour
    {
        const string k_PrefKey = "Planetarium.FirstSelectionDone";

        public CanvasGroup canvasGroup;
        public float fadeDuration = 0.8f;
        [Tooltip("Показывать при каждом запуске (для отладки)")]
        public bool alwaysShow;

        float m_Alpha;
        float m_Target;
        bool m_Dismissed;

        void Awake()
        {
            canvasGroup.alpha = 0f;
            gameObject.SetActive(alwaysShow || PlayerPrefs.GetInt(k_PrefKey, 0) == 0);
        }

        public void ShowAt(Vector3 position, Vector3 headPosition)
        {
            if (!gameObject.activeSelf) return;
            transform.position = position;
            Vector3 dir = position - headPosition;
            if (dir.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            m_Target = 1f;
        }

        /// <summary>Временно скрыть (например, пока открыто обучение), не отмечая подсказку как пройденную.</summary>
        public void Suspend()
        {
            if (!gameObject.activeSelf) return;
            m_Target = 0f;
        }

        public void Dismiss()
        {
            if (!gameObject.activeSelf) return;
            m_Target = 0f;
            m_Dismissed = true;
            PlayerPrefs.SetInt(k_PrefKey, 1);
            PlayerPrefs.Save();
        }

        void Update()
        {
            if (Mathf.Approximately(m_Alpha, m_Target))
            {
                if (m_Dismissed && m_Alpha <= 0f)
                    gameObject.SetActive(false);
                return;
            }
            m_Alpha = Mathf.MoveTowards(m_Alpha, m_Target, Time.unscaledDeltaTime / fadeDuration);
            canvasGroup.alpha = m_Alpha;
        }
    }
}
