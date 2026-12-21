using System.Collections;
using NUnit.Framework;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// Hosts the Sandbox scene for each test and offers a virtual keyboard. Real input devices are
    /// disabled while a test runs so the person at the machine cannot disturb it.
    /// </summary>
    public abstract class SandboxTestBase
    {
        protected Keyboard _keyboard;
        readonly System.Collections.Generic.List<InputDevice> _disabledDevices = new System.Collections.Generic.List<InputDevice>();
        InputSettings.BackgroundBehavior _savedBackground;
        InputSettings.EditorInputBehaviorInPlayMode _savedEditorBehavior;

        /// <summary>Traffic stays off unless a test class is about it, so cars do not wander into other tests.</summary>
        protected virtual bool WithTraffic => false;
        /// <summary>Civilians phone crimes in only where a test class is about them, so a passer-by cannot change
        /// a robber's heat in the middle of another test.</summary>
        protected virtual bool WithWitnesses => false;
        /// <summary>AI police officers (GDD §9.3) are not spawned unless a test class is about them, so an officer's eyes
        /// or force cannot change a robber's heat or health in the middle of another test.</summary>
        protected virtual bool WithPolice => false;
        /// <summary>With police, officers in cruisers too (GDD §9.3) only where a test class is about them: the tests of
        /// officers on foot count and place the officers on foot.</summary>
        protected virtual bool WithCruisers => false;
        /// <summary>With police, the dispatcher too (GDD §9.3) only where a test class is about it: the other police
        /// tests count on the patrols alone, whatever heat they give the robber.</summary>
        protected virtual bool WithDispatcher => false;
        /// <summary>Everyone owns every weapon of their team, as before the gun shop existed (GDD §8.1).</summary>
        protected virtual bool WithAllWeapons => true;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            StealAndRun.AI.TrafficSpawner.Enabled = WithTraffic;
            StealAndRun.Heat.Witness.Enabled = WithWitnesses;
            StealAndRun.AI.PoliceSpawner.Enabled = WithPolice;
            StealAndRun.AI.PoliceSpawner.Cruisers = WithCruisers;
            StealAndRun.AI.PoliceDispatcher.Enabled = WithDispatcher;
            StealAndRun.AI.PoliceDispatcher.TestHeat = null;
            // The tests were written with every gun in hand; the shop tests switch this off themselves.
            StealAndRun.Combat.WeaponHandler.AllWeaponsForDev = WithAllWeapons;
            // The test, not dev keys left in this editor's PlayerPrefs, decides what DevAutoHost's session has.
            StealAndRun.Net.DevAutoHost.UnderTest = true;

            // Simulated input must arrive even when the editor window is not focused.
            _savedBackground = InputSystem.settings.backgroundBehavior;
            _savedEditorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;

            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Single);

            float deadline = Time.realtimeSinceStartup + 10f;
            while (PlayerAvatar.Local == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNotNull(PlayerAvatar.Local, "DevAutoHost should host and spawn the local player");

            // Real devices must not interfere: disable them and drive a virtual keyboard instead.
            _disabledDevices.Clear();
            foreach (var device in InputSystem.devices)
                if ((device is Pointer || device is Keyboard) && device.enabled)
                {
                    InputSystem.DisableDevice(device);
                    _disabledDevices.Add(device);
                }
            _keyboard = InputSystem.AddDevice<Keyboard>("TestKeyboard");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            _keyboard = null;
            foreach (var device in _disabledDevices) InputSystem.EnableDevice(device);
            _disabledDevices.Clear();
            InputSystem.settings.backgroundBehavior = _savedBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = _savedEditorBehavior;
            StealAndRun.AI.TrafficSpawner.Enabled = true;
            StealAndRun.Heat.Witness.Enabled = true;
            StealAndRun.Vehicles.CarTheft.ForceAlarm = null;

            var network = NetworkManager.Singleton;
            if (network != null)
            {
                network.Shutdown();
                while (network.ShutdownInProgress) yield return null;
                Object.Destroy(network.gameObject);
            }
            // Only now: with the server gone, no officer can spawn into the session being shut down.
            StealAndRun.AI.PoliceSpawner.Enabled = true;
            StealAndRun.AI.PoliceSpawner.Cruisers = true;
            StealAndRun.AI.PoliceDispatcher.Enabled = true;
            StealAndRun.AI.PoliceDispatcher.TestHeat = null;
            StealAndRun.Combat.WeaponHandler.AllWeaponsForDev = false;
            StealAndRun.Net.DevAutoHost.UnderTest = false;
            yield return null;
        }

        protected void Hold(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

        /// <summary>Average speed along the path actually travelled (robust to the camera turning).</summary>
        protected IEnumerator MeasureSpeed(System.Action<float> report, float settle = 0.5f, float window = 1.5f)
        {
            var t = PlayerAvatar.Local.transform;
            yield return new WaitForSeconds(settle);
            Vector3 last = t.position;
            float t0 = Time.time, path = 0f;
            while (Time.time - t0 < window)
            {
                yield return null;
                path += Vector3.Distance(last, t.position);
                last = t.position;
            }
            report(path / (Time.time - t0));
        }

        protected static IEnumerator WaitUntil(System.Func<bool> condition, float timeout = 5f)
        {
            float deadline = Time.time + timeout;
            while (!condition() && Time.time < deadline) yield return null;
        }
    }
}
