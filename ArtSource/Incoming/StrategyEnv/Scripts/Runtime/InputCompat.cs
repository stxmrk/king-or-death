using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace StrategyEnv
{
    /// <summary>Тонкая обёртка: работает и со старым Input Manager, и с новым Input System.</summary>
    public static class InputCompat
    {
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        public static Vector2 MousePosition => Input.mousePosition;
        public static bool LeftClickDown => Input.GetMouseButtonDown(0);
        public static bool RightClickDown => Input.GetMouseButtonDown(1);
        public static bool RotateStepDown => Input.GetKeyDown(KeyCode.R);
        public static bool RotateLeft => Input.GetKey(KeyCode.Q);
        public static bool RotateRight => Input.GetKey(KeyCode.E);
        public static bool ToggleSnapDown => Input.GetKeyDown(KeyCode.G);
        public static bool CancelDown => Input.GetKeyDown(KeyCode.Escape);
        public static bool ShiftHeld => Input.GetKey(KeyCode.LeftShift);
#else
        public static Vector2 MousePosition => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        public static bool LeftClickDown => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public static bool RightClickDown => Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
        public static bool RotateStepDown => Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        public static bool RotateLeft => Keyboard.current != null && Keyboard.current.qKey.isPressed;
        public static bool RotateRight => Keyboard.current != null && Keyboard.current.eKey.isPressed;
        public static bool ToggleSnapDown => Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame;
        public static bool CancelDown => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        public static bool ShiftHeld => Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
#endif
    }
}
