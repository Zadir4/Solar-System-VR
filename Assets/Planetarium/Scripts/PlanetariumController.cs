using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Planetarium
{
    /// <summary>
    /// Состояния планетария: Overview → Focusing → Focused → Returning → Overview.
    /// Ввод во время переходов (Focusing/Returning) игнорируется.
    /// </summary>
    public class PlanetariumController : MonoBehaviour
    {
        public enum State
        {
            Overview,
            Focusing,
            Focused,
            Returning
        }

        [Header("Ссылки")]
        public SolarSystemRoot system;
        public SimulationClock clock;
        public Transform head;
        public PlanetariumInput input;
        public XRRayInteractor leftRay;
        public XRRayInteractor rightRay;
        public Transform leftController;
        public Transform rightController;
        public HapticImpulsePlayer leftHaptics;
        public HapticImpulsePlayer rightHaptics;
        public InfoPanel infoPanel;
        public HoverLabel hoverLabel;
        public FirstRunHint hint;
        public TutorialPanel tutorial;
        public PlanetariumAudio sound;

        [Header("Фокус")]
        [Tooltip("Расстояние от глаз до тела в фокусе, м")]
        public float focusDistance = 1.1f;
        [Tooltip("Насколько ниже линии взгляда, м")]
        public float focusDrop = 0.12f;
        [Tooltip("Смещение тела влево, чтобы тело и панель были по центру, м")]
        public float focusLeftShift = 0.22f;
        public float flyDuration = 1.3f;
        public float returnDuration = 1.2f;
        public float fadeDuration = 0.6f;
        [Range(0f, 1f)] public float fadedLevel = 0.12f;
        [Tooltip("Высота дуги при перелёте, м")]
        public float flyArc = 0.06f;
        [Tooltip("Скорость авто-вращения в фокусе, град/с")]
        public float focusSpinDegPerSec = 16f;
        [Tooltip("Яркость Солнца в фокусе снижается на эту долю")]
        [Range(0f, 0.9f)] public float sunFocusDim = 0.55f;
        public float panelGap = 0.07f;
        [Tooltip("Минимальный угол раскрытия экватора (колец) к взгляду в фокусе, градусы: ось плавно доворачивается")]
        [Range(0f, 60f)] public float minEquatorOpeningDeg = 25f;

        [Header("Вращение рукой")]
        [Tooltip("Градусов поворота на метр движения контроллера с зажатым grip")]
        public float gripRotationGain = 420f;
        [Tooltip("Скорость вращения стиком, град/с")]
        public float stickRotationSpeed = 110f;
        [Tooltip("Скорость прокрутки описания стиком, мм/с")]
        public float stickScrollSpeed = 380f;
        public float stickDeadZone = 0.25f;
        [Tooltip("Затухание инерции после отпускания grip, 1/с")]
        public float inertiaDamping = 2.5f;
        [Tooltip("Время, за которое авто-вращение плавно возвращается после отпускания, с")]
        public float autoSpinResumeTime = 1.2f;

        [Header("Наведение")]
        public float highlightSpeed = 6f;
        public float hoverHapticAmplitude = 0.15f;
        public float hoverHapticDuration = 0.04f;

        [Header("Размещение")]
        public float recenterDuration = 0.6f;
        [Tooltip("Максимальное ожидание трекинга головы при старте, с")]
        public float initialPlacementTimeout = 2f;

        public State CurrentState => m_State;

        State m_State = State.Overview;
        readonly CelestialBody[] m_Hovered = new CelestialBody[2];
        CelestialBody m_LastHovered;
        float[] m_Highlight;
        CelestialBody[] m_Bodies;

        CelestialBody m_Focus;
        float m_T;
        Vector3 m_StartPos, m_TargetPos;
        float m_StartScale, m_TargetScale;
        Quaternion m_ManipStart;
        Quaternion m_ManipFocusFrom, m_ManipFocusTo;
        float m_Fade = 1f;
        float m_FadeFrom = 1f;
        Vector3 m_FocusLightDir;

        // Вращение рукой
        int m_GripHand = -1;
        Vector3 m_LastGripPos;
        Vector3 m_AngularVelocity; // град/с вокруг мировых осей (x — вокруг right, y — вокруг up)
        float m_AutoSpinWeight = 1f;

        // Перецентровка
        bool m_Recentering;
        float m_RecenterT;
        Vector3 m_RecenterFromPos, m_RecenterToPos;
        Quaternion m_RecenterFromRot, m_RecenterToRot;

        void Awake()
        {
            m_Bodies = system != null ? system.bodies : new CelestialBody[0];
            m_Highlight = new float[m_Bodies.Length];
            for (int i = 0; i < m_Bodies.Length; i++)
            {
                var body = m_Bodies[i];
                if (body == null || body.interactable == null) continue;
                // Подписки создаются один раз при старте
                body.interactable.hoverEntered.AddListener(args => OnHoverEntered(body, args));
                body.interactable.hoverExited.AddListener(args => OnHoverExited(body, args));
            }
        }

        IEnumerator Start()
        {
            // Ждём, пока трекинг головы даст реальную позицию (иначе система встанет на высоте 0)
            float waited = 0f;
            while (waited < initialPlacementTimeout && head != null && head.localPosition.sqrMagnitude < 0.0001f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            yield return null;
            if (head != null && system != null)
            {
                system.PlaceInFront(head);
                if (tutorial != null && tutorial.ShouldAutoOpen) OpenTutorial();
                else PlaceHint();
            }
        }

        void PlaceHint()
        {
            if (hint == null || head == null) return;
            Vector3 fwd = FlatForward();
            hint.ShowAt(head.position + fwd * 1.5f + Vector3.down * 0.42f, head.position);
        }

        Vector3 FlatForward()
        {
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            return fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
        }

        int HandOf(IXRInteractor interactor)
        {
            if (interactor == null) return -1;
            if (rightRay != null && ReferenceEquals(interactor, rightRay)) return (int)Hand.Right;
            if (leftRay != null && ReferenceEquals(interactor, leftRay)) return (int)Hand.Left;
            return -1;
        }

        void OnHoverEntered(CelestialBody body, HoverEnterEventArgs args)
        {
            int hand = HandOf(args.interactorObject);
            if (hand < 0) return;
            m_Hovered[hand] = body;
            if (m_State != State.Overview || TutorialOpen) return;

            m_LastHovered = body;
            if (hoverLabel != null) hoverLabel.Show(body.data.displayName, body.labelAnchor != null ? body.labelAnchor : body.transform);
            if (sound != null) sound.PlayHover();
            Haptic(hand, hoverHapticAmplitude, hoverHapticDuration);
        }

        void OnHoverExited(CelestialBody body, HoverExitEventArgs args)
        {
            int hand = HandOf(args.interactorObject);
            if (hand < 0) return;
            if (m_Hovered[hand] == body) m_Hovered[hand] = null;

            var other = m_Hovered[1 - hand];
            if (m_State == State.Overview)
            {
                if (other != null)
                {
                    m_LastHovered = other;
                    if (hoverLabel != null) hoverLabel.Show(other.data.displayName, other.labelAnchor != null ? other.labelAnchor : other.transform);
                }
                else if (m_LastHovered == body)
                {
                    m_LastHovered = null;
                    if (hoverLabel != null) hoverLabel.Hide();
                }
            }
        }

        void Haptic(int hand, float amplitude, float duration)
        {
            var player = hand == (int)Hand.Left ? leftHaptics : rightHaptics;
            if (player != null) player.SendHapticImpulse(amplitude, duration);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            UpdateHighlights(dt);
            if (UpdateTutorial()) return;

            switch (m_State)
            {
                case State.Overview: UpdateOverview(dt); break;
                case State.Focusing: UpdateFocusing(dt); break;
                case State.Focused: UpdateFocused(dt); break;
                case State.Returning: UpdateReturning(dt); break;
            }
        }

        void UpdateHighlights(float dt)
        {
            for (int i = 0; i < m_Bodies.Length; i++)
            {
                var b = m_Bodies[i];
                if (b == null) continue;
                bool on = m_State == State.Overview && !TutorialOpen && (b == m_Hovered[0] || b == m_Hovered[1]);
                m_Highlight[i] = Mathf.MoveTowards(m_Highlight[i], on ? 1f : 0f, dt * highlightSpeed);
                b.SetHighlight(m_Highlight[i]);
            }
        }

        // ---------------- Обучение ----------------

        bool m_TutorialQueued;
        bool TutorialOpen => tutorial != null && tutorial.IsOpen;

        /// <summary>Обрабатывает кнопку меню и листание обучения. true — ввод в этом кадре занят обучением.</summary>
        bool UpdateTutorial()
        {
            if (tutorial == null || input == null || head == null) return false;
            bool menu = input.MenuPressedThisFrame;

            if (tutorial.IsOpen)
            {
                if (menu) CloseTutorial();
                else if (input.AnyTriggerPressedThisFrame)
                {
                    if (tutorial.Next()) { if (sound != null) sound.PlayPanel(); }
                    else CloseTutorial();
                }
                return true;
            }

            if (!menu) return false;
            if (m_State == State.Overview)
            {
                OpenTutorial();
                return true;
            }
            if (m_State == State.Focused)
            {
                // Из режима фокуса: сначала планета возвращается на орбиту, затем открывается обучение
                m_TutorialQueued = true;
                BeginReturn((int)Hand.Left);
                return true;
            }
            return false;
        }

        void OpenTutorial()
        {
            m_TutorialQueued = false;
            if (m_Recentering)
            {
                system.transform.SetPositionAndRotation(m_RecenterToPos, m_RecenterToRot);
                m_Recentering = false;
            }
            if (hoverLabel != null) hoverLabel.Hide();
            if (hint != null) hint.Suspend();
            tutorial.Open(head);
            if (sound != null) sound.PlayPanel();
        }

        void CloseTutorial()
        {
            tutorial.Close();
            if (sound != null) sound.PlayReturn();
            PlaceHint(); // подсказка появится, только если пользователь ещё ни разу не выбирал планету
        }

        // ---------------- Overview ----------------

        void UpdateOverview(float dt)
        {
            if (input != null)
            {
                bool recenter = input.RecenterPressedThisFrame(Hand.Left) || input.RecenterPressedThisFrame(Hand.Right) ||
                                input.KeyboardRecenterPressedThisFrame;
                if (recenter && head != null) BeginRecenter();

                for (int h = 1; h >= 0; h--)
                {
                    if (input.TriggerPressedThisFrame((Hand)h) && m_Hovered[h] != null)
                    {
                        BeginFocus(m_Hovered[h], h);
                        return;
                    }
                }
                if (input.KeyboardTriggerPressedThisFrame)
                {
                    var target = m_Hovered[1] != null ? m_Hovered[1] : m_Hovered[0];
                    if (target != null)
                    {
                        BeginFocus(target, m_Hovered[1] != null ? 1 : 0);
                        return;
                    }
                }
            }

            if (m_Recentering)
            {
                m_RecenterT = Mathf.Min(1f, m_RecenterT + dt / recenterDuration);
                float e = Easing.InOutCubic(m_RecenterT);
                system.transform.SetPositionAndRotation(
                    Vector3.Lerp(m_RecenterFromPos, m_RecenterToPos, e),
                    Quaternion.Slerp(m_RecenterFromRot, m_RecenterToRot, e));
                if (m_RecenterT >= 1f) m_Recentering = false;
            }
        }

        void BeginRecenter()
        {
            m_Recentering = true;
            m_RecenterT = 0f;
            m_RecenterFromPos = system.transform.position;
            m_RecenterFromRot = system.transform.rotation;
            system.ComputePlacement(head, out m_RecenterToPos, out m_RecenterToRot);
            if (sound != null) sound.PlayPanel();
        }

        // ---------------- Focusing ----------------

        void BeginFocus(CelestialBody body, int hand)
        {
            m_State = State.Focusing;
            m_Recentering = false;
            m_Focus = body;
            m_T = 0f;
            m_FadeFrom = m_Fade;

            clock.SetPaused(true);
            body.IsDetached = true;

            m_StartPos = body.transform.position;
            m_StartScale = body.ScaleMultiplier;

            Vector3 fwd = FlatForward();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            m_TargetPos = head.position + fwd * focusDistance + Vector3.down * focusDrop - right * focusLeftShift;

            // Масштаб так, чтобы мировой диаметр был одинаковым для всех тел (Меркурий и Юпитер)
            float worldRadiusAtOne = body.visualRadius * body.transform.parent.lossyScale.x;
            float diameter = body.data != null ? body.data.focusDiameter : 0.45f;
            m_TargetScale = Mathf.Max(0.01f, diameter * 0.5f / Mathf.Max(1e-5f, worldRadiusAtOne));

            // Свет «фокуса»: сверху-слева-спереди от пользователя (направление НА источник)
            m_FocusLightDir = (-fwd * 0.75f + Vector3.up * 0.45f - right * 0.55f).normalized;

            m_AngularVelocity = Vector3.zero;
            m_AutoSpinWeight = 1f;
            m_GripHand = -1;

            // Если смотрим почти в плоскость экватора (кольца Сатурна видны «ребром»), слегка доворачиваем ось
            m_ManipFocusFrom = body.manipPivot.rotation;
            m_ManipFocusTo = m_ManipFocusFrom;
            Vector3 pole = body.tiltPivot.up;
            Vector3 toViewer = (head.position - m_TargetPos).normalized;
            float a = Vector3.Angle(pole, toViewer);
            float opening = Mathf.Abs(90f - a);
            if (opening < minEquatorOpeningDeg)
            {
                float delta = (minEquatorOpeningDeg - opening) * Mathf.Deg2Rad;
                Vector3 newPole = Vector3.RotateTowards(pole, a <= 90f ? toViewer : -toViewer, delta, 0f);
                m_ManipFocusTo = Quaternion.FromToRotation(pole, newPole) * m_ManipFocusFrom;
            }

            if (hoverLabel != null) hoverLabel.Hide();
            if (hint != null) hint.Dismiss();
            if (sound != null)
            {
                sound.PlaySelect();
                sound.SetDucked(true);
            }
            Haptic(hand, 0.5f, 0.12f);
        }

        void UpdateFocusing(float dt)
        {
            m_T = Mathf.Min(1f, m_T + dt / flyDuration);
            float e = Easing.InOutCubic(m_T);
            ApplyBodyPose(m_StartPos, m_TargetPos, m_StartScale, m_TargetScale, e);
            m_Focus.manipPivot.rotation = Quaternion.Slerp(m_ManipFocusFrom, m_ManipFocusTo, e);

            m_Fade = Mathf.Lerp(m_FadeFrom, fadedLevel, Easing.InOutQuad(Mathf.Clamp01(m_T * flyDuration / fadeDuration)));
            system.SetFadeExcept(m_Focus, m_Fade);
            m_Focus.SetFade(1f);
            m_Focus.SetFocusLight(e, m_FocusLightDir);
            if (m_Focus.data.kind == CelestialBodyKind.Star) m_Focus.SetDim(sunFocusDim * e);

            if (m_T >= 1f)
            {
                m_State = State.Focused;
                ShowPanel();
            }
        }

        void ApplyBodyPose(Vector3 fromPos, Vector3 toPos, float fromScale, float toScale, float e)
        {
            Vector3 pos = Vector3.Lerp(fromPos, toPos, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * flyArc);
            // Масштаб интерполируем в логарифмической шкале — рост воспринимается равномерным
            float scale = Mathf.Exp(Mathf.Lerp(Mathf.Log(fromScale), Mathf.Log(toScale), e));
            m_Focus.transform.position = pos;
            m_Focus.ScaleMultiplier = scale;
        }

        void ShowPanel()
        {
            if (infoPanel == null) return;
            Vector3 fwd = FlatForward();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            float bodyRadius = m_Focus.data.focusDiameter * 0.5f;
            if (m_Focus.data.hasRings) bodyRadius *= m_Focus.data.ringRadii.y;
            Vector3 panelPos = m_TargetPos + right * (bodyRadius + panelGap) + Vector3.up * focusDrop * 0.5f;

            infoPanel.Show(m_Focus.data);
            infoPanel.transform.position = panelPos;
            // Панель повёрнута к глазам пользователя
            Vector3 look = panelPos - head.position;
            infoPanel.transform.rotation = Quaternion.LookRotation(look, Vector3.up);
            if (sound != null) sound.PlayPanel();
        }

        // ---------------- Focused ----------------

        void UpdateFocused(float dt)
        {
            // Второе нажатие курка в любом месте — возврат
            if (input.TriggerPressedThisFrame(Hand.Left) || input.TriggerPressedThisFrame(Hand.Right) || input.KeyboardTriggerPressedThisFrame)
            {
                int hand = input.TriggerPressedThisFrame(Hand.Left) ? 0 : 1;
                BeginReturn(hand);
                return;
            }

            Vector3 fwd = FlatForward();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            // Grip: тело поворачивается вслед за движением руки (как глобус под ладонью), со сглаживанием
            int gripHand = -1;
            if (input.GripHeld(Hand.Right)) gripHand = 1;
            else if (input.GripHeld(Hand.Left)) gripHand = 0;
            Transform ctrl = gripHand == 1 ? rightController : gripHand == 0 ? leftController : null;

            if (gripHand >= 0 && ctrl != null)
            {
                if (m_GripHand != gripHand) m_LastGripPos = ctrl.position;
                Vector3 delta = ctrl.position - m_LastGripPos;
                m_LastGripPos = ctrl.position;
                // Движение руки вправо → передняя сторона уходит вправо (поворот вокруг вертикали),
                // вверх → передняя сторона поднимается (поворот вокруг горизонтали «вправо»)
                Vector3 measured = new Vector3(Vector3.Dot(delta, Vector3.up), -Vector3.Dot(delta, right), 0f) * gripRotationGain / Mathf.Max(dt, 1e-4f);
                m_AngularVelocity = Vector3.Lerp(m_AngularVelocity, measured, 1f - Mathf.Exp(-18f * dt));
                m_AutoSpinWeight = 0f;
            }
            else
            {
                m_AngularVelocity *= Mathf.Exp(-inertiaDamping * dt);
                m_AutoSpinWeight = Mathf.MoveTowards(m_AutoSpinWeight, 1f, dt / autoSpinResumeTime);
            }
            m_GripHand = gripHand;

            // Стик: горизонталь — вращение, вертикаль — прокрутка описания
            Vector2 stick = input.Stick(Hand.Right);
            Vector2 stickL = input.Stick(Hand.Left);
            if (stickL.sqrMagnitude > stick.sqrMagnitude) stick = stickL;
            float sx = Mathf.Abs(stick.x) > stickDeadZone ? stick.x : 0f;
            float sy = Mathf.Abs(stick.y) > stickDeadZone ? stick.y : 0f;
            float stickYaw = -sx * stickRotationSpeed;
            if (infoPanel != null && sy != 0f) infoPanel.Scroll(-sy * stickScrollSpeed * dt);

            float pitch = m_AngularVelocity.x * dt;
            float yaw = (m_AngularVelocity.y + stickYaw) * dt;
            if (pitch != 0f || yaw != 0f)
            {
                var manip = m_Focus.manipPivot;
                manip.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, right) * manip.rotation;
            }

            // Авто-вращение вокруг собственной оси (с учётом направления: Венера и Уран — ретроградные)
            float sign = m_Focus.data.rotationPeriodHours < 0 ? -1f : 1f;
            m_Focus.extraSpinDeg += sign * focusSpinDegPerSec * m_AutoSpinWeight * dt;
        }

        // ---------------- Returning ----------------

        void BeginReturn(int hand)
        {
            m_State = State.Returning;
            m_T = 0f;
            m_StartPos = m_Focus.transform.position;
            m_StartScale = m_Focus.ScaleMultiplier;
            m_ManipStart = m_Focus.manipPivot.localRotation;
            m_FadeFrom = m_Fade;
            m_AngularVelocity = Vector3.zero;

            if (infoPanel != null) infoPanel.Hide();
            if (sound != null)
            {
                sound.PlayReturn();
                sound.SetDucked(false);
            }
            Haptic(hand, 0.4f, 0.1f);
        }

        void UpdateReturning(float dt)
        {
            m_T = Mathf.Min(1f, m_T + dt / returnDuration);
            float e = Easing.InOutCubic(m_T);

            // Часы стоят, поэтому точка орбиты неподвижна; берём её актуальную мировую позицию
            // (на случай, если корень системы сдвинулся).
            Vector3 orbitWorld = m_Focus.transform.parent.TransformPoint(m_Focus.OrbitalLocalPosition);
            ApplyBodyPose(m_StartPos, orbitWorld, m_StartScale, 1f, e);
            m_Focus.manipPivot.localRotation = Quaternion.Slerp(m_ManipStart, Quaternion.identity, e);
            m_Focus.SetFocusLight(1f - e, m_FocusLightDir);
            if (m_Focus.data.kind == CelestialBodyKind.Star) m_Focus.SetDim(sunFocusDim * (1f - e));

            // Система проявляется во второй половине возврата
            float fe = Easing.InOutQuad(Mathf.Clamp01((m_T - 0.35f) / 0.65f));
            m_Fade = Mathf.Lerp(m_FadeFrom, 1f, fe);
            system.SetFadeExcept(m_Focus, m_Fade);

            if (m_T >= 1f)
            {
                m_Focus.IsDetached = false;
                m_Focus.ScaleMultiplier = 1f;
                m_Focus.manipPivot.localRotation = Quaternion.identity;
                m_Focus.transform.localPosition = m_Focus.OrbitalLocalPosition;
                m_Focus.SetFocusLight(0f, m_FocusLightDir);
                m_Focus.SetDim(0f);
                m_Focus = null;
                m_State = State.Overview;
                // Движение продолжается с того же момента симуляции: часы просто снимаются с паузы
                clock.SetPaused(false);
                if (m_TutorialQueued) OpenTutorial();
            }
        }
    }

    public static class Easing
    {
        public static float InOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
        }

        public static float InOutQuad(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;
        }
    }
}
