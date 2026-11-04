#if UNITY_EDITOR || DEVELOPMENT_BUILD || JUJUTSU_LOCAL_QA
using System;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Diagnostics
{
    internal sealed class DuelVerificationInput : IDisposable
    {
        private readonly Keyboard priorKeyboard = Keyboard.current;
        private readonly Mouse priorMouse = Mouse.current;
        private readonly bool restoreKeyboard, restoreMouse;
        public Keyboard TestKeyboard { get; }
        public Mouse TestMouse { get; }

        public DuelVerificationInput()
        {
            restoreKeyboard = priorKeyboard != null && priorKeyboard.enabled;
            restoreMouse = priorMouse != null && priorMouse.enabled;
            if (restoreKeyboard) InputSystem.DisableDevice(priorKeyboard);
            if (restoreMouse) InputSystem.DisableDevice(priorMouse);
            TestKeyboard = InputSystem.AddDevice<Keyboard>();
            TestMouse = InputSystem.AddDevice<Mouse>();
        }

        public void Dispose()
        {
            if (TestKeyboard.added) InputSystem.RemoveDevice(TestKeyboard);
            if (TestMouse.added) InputSystem.RemoveDevice(TestMouse);
            if (restoreKeyboard && priorKeyboard.added)
            {
                InputSystem.EnableDevice(priorKeyboard);
                priorKeyboard.MakeCurrent();
            }
            if (restoreMouse && priorMouse.added)
            {
                InputSystem.EnableDevice(priorMouse);
                priorMouse.MakeCurrent();
            }
        }
    }
}
#endif
