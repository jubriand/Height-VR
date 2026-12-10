using UnityEngine;
using UnityEngine.XR;

namespace VRStudy
{
    /// <summary>
    /// Enregistre à chaque frame (ou à fréquence fixe) la pose et la cinématique du casque, sur 3 axes :
    ///  - orientation (quaternion + angles d'Euler en degrés, -180..180)
    ///  - vitesse angulaire (rad/s) et accélération linéaire (m/s²) fournies par le runtime du casque
    ///    (fusion IMU + tracking du Quest), si le runtime les expose
    ///  - les mêmes grandeurs recalculées par dérivation de la pose (toujours disponibles) pour contrôle.
    /// Repère : espace de tracking Unity (X droite, Y haut, Z avant ; main gauche), origine au sol.
    /// Note : le Quest n'expose pas l'IMU brute à 500-1000 Hz aux applications ; on obtient les valeurs
    /// filtrées à la fréquence d'affichage (72/90/120 Hz).
    /// </summary>
    [DefaultExecutionOrder(1000)] // après la mise à jour du tracking et de la tâche
    public class HeadImuLogger : MonoBehaviour
    {
        public DataSession Session;
        public bool logEveryFrame = true;
        public float sampleRateHz = 72f;

        InputDevice head;
        bool havePrev, havePrevVel;
        Vector3 prevPos, prevVel;
        Quaternion prevRot;
        double prevT, lastSample = -1;
        long frame;
        float flushTimer;
        readonly float[] lslBuf = new float[LslStreams.ImuChannels.Length];

        void OnEnable()
        {
            Application.onBeforeRender += OnBeforeRender;
        }

        void OnDisable()
        {
            Application.onBeforeRender -= OnBeforeRender;
        }

        // onBeforeRender : la pose est la plus récente possible (celle utilisée pour l'image affichée)
        void OnBeforeRender()
        {
            if (Session == null) return;
            double t = StudyClock.Seconds;
            if (!logEveryFrame && lastSample >= 0 && t - lastSample < 1.0 / sampleRateHz) return;
            if (lastSample >= 0 && t - lastSample < 1e-4) return; // onBeforeRender peut être appelé 2x par frame
            lastSample = t;
            Sample(t);
        }

        void Update()
        {
            flushTimer += Time.unscaledDeltaTime;
            if (Session != null && flushTimer > 1f) { flushTimer = 0; Session.FlushAll(); }
        }

        void Sample(double t)
        {
            if (!head.isValid) head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (!head.isValid) head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);

            bool tracked = false;
            Vector3 pos = Vector3.zero, angVel = Vector3.zero, acc = Vector3.zero, vel = Vector3.zero, angAcc = Vector3.zero;
            Quaternion rot = Quaternion.identity;
            string srcAng = "none", srcAcc = "none";

            if (head.isValid)
            {
                head.TryGetFeatureValue(CommonUsages.isTracked, out tracked);
                if (!head.TryGetFeatureValue(CommonUsages.devicePosition, out pos))
                    head.TryGetFeatureValue(CommonUsages.centerEyePosition, out pos);
                if (!head.TryGetFeatureValue(CommonUsages.deviceRotation, out rot))
                    head.TryGetFeatureValue(CommonUsages.centerEyeRotation, out rot);
                if (head.TryGetFeatureValue(CommonUsages.deviceAngularVelocity, out angVel)) srcAng = "device";
                else if (head.TryGetFeatureValue(CommonUsages.centerEyeAngularVelocity, out angVel)) srcAng = "centereye";
                if (head.TryGetFeatureValue(CommonUsages.deviceAcceleration, out acc)) srcAcc = "device";
                else if (head.TryGetFeatureValue(CommonUsages.centerEyeAcceleration, out acc)) srcAcc = "centereye";
                head.TryGetFeatureValue(CommonUsages.deviceVelocity, out vel);
                head.TryGetFeatureValue(CommonUsages.deviceAngularAcceleration, out angAcc);
            }
            else if (Camera.main != null)
            {
                // éditeur sans casque : on enregistre au moins la caméra
                pos = Camera.main.transform.localPosition;
                rot = Camera.main.transform.localRotation;
            }

            // dérivées de la pose (repère local de la tête pour la vitesse angulaire)
            double dt = havePrev ? t - prevT : 0;
            Vector3 angDer = new Vector3(float.NaN, float.NaN, float.NaN);
            Vector3 accDer = new Vector3(float.NaN, float.NaN, float.NaN);
            if (havePrev && dt > 1e-5)
            {
                Quaternion dq = Quaternion.Inverse(prevRot) * rot;
                dq.ToAngleAxis(out float angDeg, out Vector3 axis);
                if (angDeg > 180f) angDeg -= 360f;
                if (float.IsInfinity(axis.x) || float.IsNaN(axis.x)) axis = Vector3.zero;
                angDer = axis * (angDeg * Mathf.Deg2Rad / (float)dt);
                Vector3 v = (pos - prevPos) / (float)dt;
                if (havePrevVel) accDer = (v - prevVel) / (float)dt;
                prevVel = v; havePrevVel = true;
            }
            prevPos = pos; prevRot = rot; prevT = t; havePrev = true;

            Vector3 e = rot.eulerAngles;
            var w = Session.Imu;
            w.Add(StudyClock.ToUnixMs(t), "0.###").Add(t).Add(frame++).Add(dt)
             .Add(StudyState.Phase).Add(StudyState.Block).Add(StudyState.BlockHasStimuli).Add(StudyState.Task)
             .Add(StudyState.TrialInBlock).Add(StudyState.StimulusActive).Add(StudyState.StimulusIndex)
             .Add(pos.x).Add(pos.y).Add(pos.z)
             .Add(rot.x).Add(rot.y).Add(rot.z).Add(rot.w)
             .Add(Wrap(e.x)).Add(Wrap(e.y)).Add(Wrap(e.z))
             .Add(angVel.x).Add(angVel.y).Add(angVel.z)
             .Add(acc.x).Add(acc.y).Add(acc.z)
             .Add(vel.x).Add(vel.y).Add(vel.z)
             .Add(angAcc.x).Add(angAcc.y).Add(angAcc.z)
             .Add(angDer.x).Add(angDer.y).Add(angDer.z)
             .Add(accDer.x).Add(accDer.y).Add(accDer.z)
             .Add(srcAng).Add(srcAcc).Add(tracked);
            w.EndRow();

            // même échantillon vers LSL (flux VRStudy_HeadIMU), horodaté au même instant que la ligne CSV
            if (LslStreams.Enabled)
            {
                int k = 0;
                void V(Vector3 v) { lslBuf[k++] = v.x; lslBuf[k++] = v.y; lslBuf[k++] = v.z; }
                V(pos);
                lslBuf[k++] = rot.x; lslBuf[k++] = rot.y; lslBuf[k++] = rot.z; lslBuf[k++] = rot.w;
                lslBuf[k++] = Wrap(e.x); lslBuf[k++] = Wrap(e.y); lslBuf[k++] = Wrap(e.z);
                V(angVel); V(acc); V(angDer); V(accDer);
                lslBuf[k++] = tracked ? 1 : 0;
                lslBuf[k++] = StudyState.Block;
                lslBuf[k++] = StudyState.TrialInBlock;
                lslBuf[k++] = StudyState.StimulusActive ? 1 : 0;
                lslBuf[k++] = StudyState.StimulusIndex;
                LslStreams.Imu.Push(lslBuf, t);
            }
        }

        static float Wrap(float deg) => deg > 180f ? deg - 360f : deg;

        void OnApplicationPause(bool paused)
        {
            // sur Quest, retirer le casque met l'application en pause : on vide tout sur disque
            if (Session == null) return;
            Session.Event(paused ? "app_paused" : "app_resumed", StudyState.Block);
            Session.FlushAll();
        }
    }
}
