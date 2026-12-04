using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace VRStudy
{
    /// <summary>
    /// Fait suivre à la caméra la pose réelle du casque (position + orientation de l'œil central),
    /// lue directement dans l'API XR de Unity : indépendant de l'Input System et de ses réglages.
    /// Sans ce suivi, l'image reste collée au regard et le décor « bouge avec la tête ».
    /// Appliqué dans Update et juste avant le rendu (latence minimale).
    /// </summary>
    [DefaultExecutionOrder(-2000)]
    public class HeadPoseDriver : MonoBehaviour
    {
        InputDevice hmd;
        readonly List<InputDevice> found = new List<InputDevice>();
        public bool Tracking { get; private set; }

        void OnEnable() => Application.onBeforeRender += Apply;
        void OnDisable() => Application.onBeforeRender -= Apply;
        void Update() => Apply();

        void Apply()
        {
            if (!hmd.isValid)
            {
                InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.HeadMounted, found);
                if (found.Count == 0) { Tracking = false; return; }
                hmd = found[0];
            }
            bool ok = false;
            if (hmd.TryGetFeatureValue(CommonUsages.centerEyePosition, out Vector3 p) ||
                hmd.TryGetFeatureValue(CommonUsages.devicePosition, out p))
            { transform.localPosition = p; ok = true; }
            if (hmd.TryGetFeatureValue(CommonUsages.centerEyeRotation, out Quaternion q) ||
                hmd.TryGetFeatureValue(CommonUsages.deviceRotation, out q))
            { transform.localRotation = q; ok = true; }
            Tracking = ok;
        }
    }
}
