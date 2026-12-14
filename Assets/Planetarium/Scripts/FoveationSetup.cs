using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Planetarium
{
    /// <summary>
    /// Включает foveated rendering через XRDisplaySubsystem (OpenXR, режим SRP Foveation).
    /// Если устройство не поддерживает — ничего не делает.
    /// </summary>
    public class FoveationSetup : MonoBehaviour
    {
        [Range(0f, 1f)] public float foveationLevel = 0.6f;
        public bool allowEyeGaze;

        static readonly List<XRDisplaySubsystem> s_Displays = new List<XRDisplaySubsystem>();
        bool m_Applied;
        float m_Timer;

        void Update()
        {
            if (m_Applied) return;
            m_Timer += Time.unscaledDeltaTime;
            if (m_Timer < 0.5f) return;
            m_Timer = 0f;

            SubsystemManager.GetSubsystems(s_Displays);
            foreach (var display in s_Displays)
            {
                if (!display.running) continue;
                display.foveatedRenderingLevel = foveationLevel;
                display.foveatedRenderingFlags = allowEyeGaze
                    ? XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed
                    : XRDisplaySubsystem.FoveatedRenderingFlags.None;
                m_Applied = true;
            }
        }
    }
}
