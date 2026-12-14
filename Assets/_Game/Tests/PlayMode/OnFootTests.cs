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
    /// Hosts the Sandbox scene and drives the local player with simulated keys.
    /// Checks the on-foot numbers in GDD §6.2.
    /// </summary>
    public class OnFootTests
    {
        // An open stretch of the Sandbox with 100 m of clear ground ahead (+Z).
        static readonly Vector3 OpenGround = new Vector3(47f, 0.1f, -52f);

        Keyboard _keyboard;
        readonly System.Collections.Generic.List<InputDevice> _disabledDevices = new System.Collections.Generic.List<InputDevice>();
        InputSettings.BackgroundBehavior _savedBackground;
        InputSettings.EditorInputBehaviorInPlayMode _savedEditorBehavior;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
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

            var network = NetworkManager.Singleton;
            if (network != null)
            {
                network.Shutdown();
                while (network.ShutdownInProgress) yield return null;
                Object.Destroy(network.gameObject);
            }
            yield return null;
        }

        void Hold(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

        /// <summary>Average speed along the path actually travelled (robust to the camera turning).</summary>
        IEnumerator MeasureSpeed(System.Action<float> report, float settle = 0.5f, float window = 1.5f)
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

        [UnityTest]
        public IEnumerator Host_spawns_local_player_on_a_spawn_point()
        {
            var avatar = PlayerAvatar.Local;
            Assert.IsTrue(NetworkManager.Singleton.IsHost);
            Assert.IsTrue(avatar.IsOwner);
            Assert.AreEqual(1, PlayerAvatar.All.Count);
            Assert.AreEqual("Player 1", avatar.PlayerName.Value.ToString());
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(avatar.Motor.IsGrounded, "player should be standing on the ground");
            Assert.Less(Mathf.Abs(avatar.transform.position.z + 17f), 0.5f, "spawn 1 is at z = -17");
        }

        [UnityTest]
        public IEnumerator Run_speed_matches_design()
        {
            PlayerAvatar.Local.Motor.Teleport(OpenGround, Quaternion.identity);
            yield return null;
            Hold(Key.W);
            float speed = 0f;
            yield return MeasureSpeed(v => speed = v);
            Assert.AreEqual(5.0f, speed, 5.0f * 0.05f);
        }

        [UnityTest]
        public IEnumerator Sprint_speed_matches_design()
        {
            PlayerAvatar.Local.Motor.Teleport(OpenGround, Quaternion.identity);
            yield return null;
            Hold(Key.W, Key.LeftShift);
            float speed = 0f;
            yield return MeasureSpeed(v => speed = v);
            Assert.AreEqual(7.2f, speed, 7.2f * 0.05f);
            Assert.IsTrue(PlayerAvatar.Local.Motor.IsSprinting);
            Assert.Less(PlayerAvatar.Local.Motor.StaminaNormalized, 0.85f, "sprinting should drain stamina");
        }

        [UnityTest]
        public IEnumerator Crouch_walk_speed_and_height()
        {
            var avatar = PlayerAvatar.Local;
            avatar.Motor.Teleport(OpenGround, Quaternion.identity);
            yield return null;
            Hold(Key.C);
            yield return null;
            Hold(Key.W);
            float speed = 0f;
            yield return MeasureSpeed(v => speed = v);
            Assert.IsTrue(avatar.Motor.IsCrouching);
            Assert.IsTrue(avatar.Crouching.Value, "crouch state is replicated");
            Assert.AreEqual(1.1f, avatar.Motor.CurrentHeight, 0.01f);
            Assert.AreEqual(2.2f, speed, 2.2f * 0.05f);
        }

        [UnityTest]
        public IEnumerator Jump_height_matches_design()
        {
            var avatar = PlayerAvatar.Local;
            avatar.Motor.Teleport(OpenGround, Quaternion.identity);
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(avatar.Motor.IsGrounded);

            float ground = avatar.transform.position.y;
            Hold(Key.Space);
            float apex = ground;
            float end = Time.time + 1.2f;
            while (Time.time < end)
            {
                apex = Mathf.Max(apex, avatar.transform.position.y);
                yield return null;
            }
            Assert.AreEqual(1.1f, apex - ground, 0.12f);
            Assert.IsTrue(avatar.Motor.IsGrounded, "should have landed again");
        }
    }
}
