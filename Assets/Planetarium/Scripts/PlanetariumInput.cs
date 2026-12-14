using UnityEngine;
using UnityEngine.InputSystem;

namespace Planetarium
{
    public enum Hand
    {
        Left = 0,
        Right = 1
    }

    /// <summary>
    /// Ввод планетария: курок, grip, стик и кнопка перецентровки для каждой руки.
    /// Привязки покрывают профили OpenXR (Oculus Touch / Meta Quest Touch Plus) и XR Device Simulator.
    /// Действия создаются один раз в OnEnable, опрос в кадре без аллокаций.
    /// </summary>
    public class PlanetariumInput : MonoBehaviour
    {
        InputAction[] m_Trigger = new InputAction[2];
        InputAction[] m_Grip = new InputAction[2];
        InputAction[] m_Stick = new InputAction[2];
        InputAction[] m_Recenter = new InputAction[2];
        InputAction[] m_Position = new InputAction[2];
        InputAction[] m_Rotation = new InputAction[2];
        InputAction m_Menu;

        static string HandTag(int h) => h == 0 ? "{LeftHand}" : "{RightHand}";

        void OnEnable()
        {
            for (int h = 0; h < 2; h++)
            {
                string tag = HandTag(h);
                string name = h == 0 ? "Left" : "Right";

                m_Trigger[h] = new InputAction(name + "Trigger", InputActionType.Button);
                m_Trigger[h].AddBinding($"<XRController>{tag}/triggerPressed");
                m_Trigger[h].AddBinding($"<XRController>{tag}/triggerButton");

                m_Grip[h] = new InputAction(name + "Grip", InputActionType.Button);
                m_Grip[h].AddBinding($"<XRController>{tag}/gripPressed");
                m_Grip[h].AddBinding($"<XRController>{tag}/gripButton");

                m_Stick[h] = new InputAction(name + "Stick", InputActionType.Value, expectedControlType: "Vector2");
                m_Stick[h].AddBinding($"<XRController>{tag}/thumbstick");
                m_Stick[h].AddBinding($"<XRController>{tag}/primary2DAxis");

                // B (правый) / Y (левый) — вторичная кнопка контроллера
                m_Recenter[h] = new InputAction(name + "Recenter", InputActionType.Button);
                m_Recenter[h].AddBinding($"<XRController>{tag}/secondaryButton");

                m_Position[h] = new InputAction(name + "Position", InputActionType.Value, expectedControlType: "Vector3");
                m_Position[h].AddBinding($"<XRController>{tag}/devicePosition");
                m_Position[h].AddBinding($"<XRController>{tag}/pointerPosition");

                m_Rotation[h] = new InputAction(name + "Rotation", InputActionType.Value, expectedControlType: "Quaternion");
                m_Rotation[h].AddBinding($"<XRController>{tag}/deviceRotation");
                m_Rotation[h].AddBinding($"<XRController>{tag}/pointerRotation");

                m_Trigger[h].Enable();
                m_Grip[h].Enable();
                m_Stick[h].Enable();
                m_Recenter[h].Enable();
                m_Position[h].Enable();
                m_Rotation[h].Enable();
            }

            // Кнопка меню (три полоски) на левом контроллере — открыть/закрыть обучение
            m_Menu = new InputAction("LeftMenu", InputActionType.Button);
            m_Menu.AddBinding("<XRController>{LeftHand}/menu");
            m_Menu.AddBinding("<XRController>{LeftHand}/menuButton");
            m_Menu.AddBinding("<XRController>{LeftHand}/{MenuButton}");
            m_Menu.Enable();

            // Клавиатура для проверки в редакторе без шлема: Space — курок, R — перецентровка, M — обучение
            m_KeyTrigger = new InputAction("KeyTrigger", InputActionType.Button, "<Keyboard>/space");
            m_KeyRecenter = new InputAction("KeyRecenter", InputActionType.Button, "<Keyboard>/r");
            m_KeyMenu = new InputAction("KeyMenu", InputActionType.Button, "<Keyboard>/m");
            m_KeyTrigger.Enable();
            m_KeyRecenter.Enable();
            m_KeyMenu.Enable();
        }

        InputAction m_KeyTrigger, m_KeyRecenter, m_KeyMenu;

        void OnDisable()
        {
            for (int h = 0; h < 2; h++)
            {
                m_Trigger[h]?.Dispose();
                m_Grip[h]?.Dispose();
                m_Stick[h]?.Dispose();
                m_Recenter[h]?.Dispose();
                m_Position[h]?.Dispose();
                m_Rotation[h]?.Dispose();
            }
            m_Menu?.Dispose();
            m_KeyTrigger?.Dispose();
            m_KeyRecenter?.Dispose();
            m_KeyMenu?.Dispose();
        }

        public bool TriggerPressedThisFrame(Hand hand) => m_Trigger[(int)hand] != null && m_Trigger[(int)hand].WasPressedThisFrame();
        public bool GripHeld(Hand hand) => m_Grip[(int)hand] != null && m_Grip[(int)hand].IsPressed();
        public Vector2 Stick(Hand hand) => m_Stick[(int)hand] != null ? m_Stick[(int)hand].ReadValue<Vector2>() : Vector2.zero;
        public bool RecenterPressedThisFrame(Hand hand) => m_Recenter[(int)hand] != null && m_Recenter[(int)hand].WasPressedThisFrame();
        public Vector3 ControllerPosition(Hand hand) => m_Position[(int)hand] != null ? m_Position[(int)hand].ReadValue<Vector3>() : Vector3.zero;

        public bool MenuPressedThisFrame => (m_Menu != null && m_Menu.WasPressedThisFrame()) ||
                                            (m_KeyMenu != null && m_KeyMenu.WasPressedThisFrame());
        public bool AnyTriggerPressedThisFrame => TriggerPressedThisFrame(Hand.Left) || TriggerPressedThisFrame(Hand.Right) || KeyboardTriggerPressedThisFrame;

        public bool KeyboardTriggerPressedThisFrame => m_KeyTrigger != null && m_KeyTrigger.WasPressedThisFrame();
        public bool KeyboardRecenterPressedThisFrame => m_KeyRecenter != null && m_KeyRecenter.WasPressedThisFrame();
    }
}
