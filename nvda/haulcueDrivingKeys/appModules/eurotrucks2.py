"""ETS2-only speech policy; never sends or consumes keyboard input.

While ETS2 is the foreground program, no key except Ctrl stops NVDA speech.
"""

import appModuleHandler
import api
import globalVars
import inputCore
import keyboardHandler
import winUser
from utils import security
from winAPI import sessionTracking


_DRIVING_KEYS = frozenset((0x25, 0x26, 0x27, 0x28, 0x41, 0x44, 0x53, 0x57))
# Ctrl stays the stop key, alone or in a combination such as a HaulCue query.
_CONTROL_KEYS = frozenset((0x11, 0xA2, 0xA3))


class AppModule(appModuleHandler.AppModule):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self._registered = False
        inputCore.decide_executeGesture.register(self._allow_gesture)
        self._registered = True

    def _allow_gesture(self, gesture):
        if (
            isinstance(gesture, keyboardHandler.KeyboardInputGesture)
            and gesture.vkCode not in _CONTROL_KEYS
            and not any(modifier[0] in _CONTROL_KEYS for modifier in gesture.modifiers)
            and self._is_foreground_game()
            and gesture.script is None
        ):
            # A game key must not cut off an announcement the driver has to act
            # on. NVDA's getter-only AutoProperty permits a per-instance
            # override. Never return False: that would consume the gesture
            # instead of letting NVDA's ordinary input path deliver it to the game.
            gesture.speechEffectWhenExecuted = None
            if not gesture.modifiers and gesture.vkCode in _DRIVING_KEYS:
                # Only the keys held all the time while driving lose their report.
                gesture.shouldReportAsCommand = False
        return True

    def event_typedCharacter(self, obj, nextHandler, ch):
        if (
            ch in ("w", "a", "s", "d", "W", "A", "S", "D")
            and obj.appModule is self
            and self._is_foreground_game()
        ):
            # Suppress only NVDA's output event, not the Windows keystroke.
            # Do not collect driving letters in NVDA's typed-word buffer.
            return
        nextHandler()

    def _is_foreground_game(self):
        try:
            if (
                not self._registered
                or self.sleepMode
                or globalVars.appArgs.secure
                or inputCore.manager.isInputHelpActive
                or security.isRunningOnSecureDesktop()
                or sessionTracking.isLockScreenModeActive()
            ):
                return False
            # NVDA's wrapper returns PID first, unlike the Win32 function name.
            process_id, _ = winUser.getWindowThreadProcessID(winUser.getForegroundWindow())
            if process_id != self.processID:
                return False
            focus = api.getFocusObject()
            return focus.appModule is self and not focus.sleepMode
        except (AttributeError, OSError, RuntimeError):
            # A destroyed focus/window is not evidence that ETS2 is foreground.
            return False

    def terminate(self):
        if not self._registered:
            return
        try:
            super().terminate()
        finally:
            inputCore.decide_executeGesture.unregister(self._allow_gesture)
            self._registered = False
