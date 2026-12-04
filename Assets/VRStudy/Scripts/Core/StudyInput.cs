using System.Collections.Generic;
using UnityEngine;
using XRDevice = UnityEngine.XR.InputDevice;
using XRUsages = UnityEngine.XR.CommonUsages;
using XRNode = UnityEngine.XR.XRNode;
using XRDevices = UnityEngine.XR.InputDevices;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace VRStudy
{
    public enum StudyAction
    {
        Yes,          // réponse du participant : gâchette ou A (manette droite) | clavier F
        No,           // (non utilisé par la tâche TNT) manette droite B | clavier J
        Next,         // manette gauche X  | clavier Espace  (expérimentateur : lancer le bloc)
        Recenter,     // manette gauche Y  | clavier R
        Up, Down,     // stick gauche      | flèches
        Left, Right,  // stick gauche      | flèches
        Abort,        // clavier Échap (sauvegarde et arrête)
        Redo,         // clic du stick gauche | clavier E : refaire l'entraînement
        Test          // manette gauche gâchette latérale (grip) | clavier T : tester son + vibration
    }

    /// <summary>
    /// Lecture des boutons des manettes Quest via l'API XR générique (fonctionne avec Oculus XR Plugin,
    /// Meta OpenXR ou OpenXR) et du clavier (ancien ou nouveau Input System). Interrogé à chaque frame :
    /// la résolution temporelle des réponses est donc d'une frame (≈ 11 ms à 90 Hz, 14 ms à 72 Hz).
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class StudyInput : MonoBehaviour
    {
        public static StudyInput Instance { get; private set; }

        readonly Dictionary<StudyAction, bool> now = new Dictionary<StudyAction, bool>();
        readonly Dictionary<StudyAction, bool> prev = new Dictionary<StudyAction, bool>();
        readonly Dictionary<StudyAction, double> downTime = new Dictionary<StudyAction, double>();

        void Awake()
        {
            Instance = this;
            foreach (StudyAction a in System.Enum.GetValues(typeof(StudyAction))) { now[a] = false; prev[a] = false; }
        }

        void Update()
        {
            var left = XRDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            var right = XRDevices.GetDeviceAtXRNode(XRNode.RightHand);
            Vector2 stick = Vector2.zero;
            if (left.isValid) left.TryGetFeatureValue(XRUsages.primary2DAxis, out stick);

            Set(StudyAction.Yes, Btn(right, XRUsages.triggerButton) || Btn(right, XRUsages.primaryButton) || Key("f"));
            Set(StudyAction.No, Btn(right, XRUsages.secondaryButton) || Key("j"));
            Set(StudyAction.Next, Btn(left, XRUsages.primaryButton) || Key("space"));
            Set(StudyAction.Recenter, Btn(left, XRUsages.secondaryButton) || Key("r"));
            Set(StudyAction.Up, stick.y > 0.7f || Key("up"));
            Set(StudyAction.Down, stick.y < -0.7f || Key("down"));
            Set(StudyAction.Left, stick.x < -0.7f || Key("left"));
            Set(StudyAction.Right, stick.x > 0.7f || Key("right"));
            Set(StudyAction.Abort, Key("escape"));
            Set(StudyAction.Redo, Btn(left, XRUsages.primary2DAxisClick) || Key("e"));
            Set(StudyAction.Test, Btn(left, XRUsages.gripButton) || Key("t"));
        }

        void Set(StudyAction a, bool v)
        {
            prev[a] = now[a];
            now[a] = v;
            if (v && !prev[a]) downTime[a] = StudyClock.Seconds;
        }

        public bool Down(StudyAction a) => now[a] && !prev[a];
        public bool Held(StudyAction a) => now[a];
        /// <summary>Instant (horloge StudyClock) du dernier appui sur l'action.</summary>
        public double LastDownTime(StudyAction a) => downTime.TryGetValue(a, out var t) ? t : -1;

        static bool Btn(XRDevice d, UnityEngine.XR.InputFeatureUsage<bool> usage)
            => d.isValid && d.TryGetFeatureValue(usage, out bool v) && v;

        static bool Key(string k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return false;
            switch (k)
            {
                case "f": return kb.fKey.isPressed;
                case "j": return kb.jKey.isPressed;
                case "space": return kb.spaceKey.isPressed;
                case "r": return kb.rKey.isPressed;
                case "up": return kb.upArrowKey.isPressed;
                case "down": return kb.downArrowKey.isPressed;
                case "left": return kb.leftArrowKey.isPressed;
                case "right": return kb.rightArrowKey.isPressed;
                case "escape": return kb.escapeKey.isPressed;
                case "t": return kb.tKey.isPressed;
                case "e": return kb.eKey.isPressed;
            }
            return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
            switch (k)
            {
                case "f": return Input.GetKey(KeyCode.F);
                case "j": return Input.GetKey(KeyCode.J);
                case "space": return Input.GetKey(KeyCode.Space);
                case "r": return Input.GetKey(KeyCode.R);
                case "up": return Input.GetKey(KeyCode.UpArrow);
                case "down": return Input.GetKey(KeyCode.DownArrow);
                case "left": return Input.GetKey(KeyCode.LeftArrow);
                case "right": return Input.GetKey(KeyCode.RightArrow);
                case "escape": return Input.GetKey(KeyCode.Escape);
                case "t": return Input.GetKey(KeyCode.T);
                case "e": return Input.GetKey(KeyCode.E);
            }
            return false;
#else
            return false;
#endif
        }
    }
}
