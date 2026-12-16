using System;
using UnityEngine.InputSystem;

namespace DimensionTraveler.Tests
{
    // Synthetic devices must not depend on which Editor window happens to have focus.
    // Restore only the temporary focus overrides; do not replace InputSystem.settings, since
    // assigning a replacement destroys the Input System's default in-memory settings instance.
    internal sealed class SimulatedInputSettingsScope : IDisposable
    {
        private readonly InputSettings settings;
        private readonly InputSettings.BackgroundBehavior background;
#if UNITY_EDITOR
        private readonly InputSettings.EditorInputBehaviorInPlayMode editorInput;
#endif

        public SimulatedInputSettingsScope()
        {
            settings = InputSystem.settings;
            background = settings.backgroundBehavior;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            editorInput = settings.editorInputBehaviorInPlayMode;
            settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
        }

        public void Dispose()
        {
            settings.backgroundBehavior = background;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = editorInput;
#endif
        }
    }
}
