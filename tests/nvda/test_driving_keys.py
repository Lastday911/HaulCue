"""Offline tests: NVDA itself is never imported or controlled on this machine."""

import importlib.util
from pathlib import Path
import sys
from types import SimpleNamespace
import unittest
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[2]
MODULE = ROOT / "nvda" / "haulcueDrivingKeys" / "appModules" / "eurotrucks2.py"


class Decider:
    def __init__(self):
        self.handlers = []

    def register(self, handler):
        self.handlers.append(handler)

    def unregister(self, handler):
        self.handlers.remove(handler)


class KeyboardGesture:
    def __init__(self, vk_code, modifiers=()):
        self.vkCode = vk_code
        self.modifiers = modifiers
        self.speechEffectWhenExecuted = "cancel"
        self.shouldReportAsCommand = True
        self.script = None


class BaseAppModule:
    def __init__(self, process_id):
        self.processID = process_id
        self.sleepMode = False
        self.base_terminated = False

    def terminate(self):
        self.base_terminated = True


class DrivingKeysTests(unittest.TestCase):
    def setUp(self):
        self.decider = Decider()
        self.focus = None
        self.foreground_pid = 123
        self.api = SimpleNamespace(getFocusObject=lambda: self.focus)
        self.input_core = SimpleNamespace(
            decide_executeGesture=self.decider,
            manager=SimpleNamespace(isInputHelpActive=False),
        )
        self.modules = {
            "appModuleHandler": SimpleNamespace(AppModule=BaseAppModule),
            "api": self.api,
            "inputCore": self.input_core,
            "keyboardHandler": SimpleNamespace(KeyboardInputGesture=KeyboardGesture),
            "winUser": SimpleNamespace(
                getForegroundWindow=lambda: 100,
                getWindowThreadProcessID=lambda window: (self.foreground_pid, 1),
            ),
            "globalVars": SimpleNamespace(appArgs=SimpleNamespace(secure=False)),
            "utils": SimpleNamespace(security=SimpleNamespace(isRunningOnSecureDesktop=lambda: False)),
            "winAPI": SimpleNamespace(sessionTracking=SimpleNamespace(isLockScreenModeActive=lambda: False)),
        }
        self.patcher = patch.dict(sys.modules, self.modules)
        self.patcher.start()
        self.addCleanup(self.patcher.stop)
        spec = importlib.util.spec_from_file_location("haulcue_test_ets2", MODULE)
        self.module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(self.module)
        self.app = self.module.AppModule(123)
        self.focus = SimpleNamespace(appModule=self.app, processID=123, sleepMode=False)
        self.addCleanup(self.app.terminate)

    def execute(self, gesture):
        # A False result would consume the gesture: assert that it is never used.
        for handler in tuple(self.decider.handlers):
            self.assertIs(handler(gesture=gesture), True)

    def test_eight_plain_driving_keys_continue_speech_without_consuming_input(self):
        for key in (0x25, 0x26, 0x27, 0x28, ord("W"), ord("A"), ord("S"), ord("D")):
            with self.subTest(key=key):
                gesture = KeyboardGesture(key)
                self.execute(gesture)
                self.assertIsNone(gesture.speechEffectWhenExecuted)
                self.assertFalse(gesture.shouldReportAsCommand)

    def test_other_keys_including_both_controls_keep_their_speech_effect(self):
        for key in range(256):
            if key in (0x25, 0x26, 0x27, 0x28, 65, 68, 83, 87):
                continue
            with self.subTest(key=key):
                gesture = KeyboardGesture(key)
                self.execute(gesture)
                self.assertEqual("cancel", gesture.speechEffectWhenExecuted)
                self.assertTrue(gesture.shouldReportAsCommand)

    def test_modified_driving_keys_and_haulcue_queries_are_unchanged(self):
        for modifier in (0x10, 0x11, 0x12, 0x5B, 0x5C, 0xA0, 0xA2, 0xA4):
            for key in (0x25, 0x26, 0x27, 0x28, 65, 68, 83, 87):
                with self.subTest(modifier=modifier, key=key):
                    gesture = KeyboardGesture(key, ((modifier, False),))
                    self.execute(gesture)
                    self.assertEqual("cancel", gesture.speechEffectWhenExecuted)

    def test_foreground_process_must_match_even_if_nvda_focus_is_stale(self):
        self.foreground_pid = 456
        gesture = KeyboardGesture(87)
        self.execute(gesture)
        self.assertEqual("cancel", gesture.speechEffectWhenExecuted)

    def test_focus_must_belong_to_this_app_module(self):
        for focus in (None, SimpleNamespace(appModule=object(), processID=456)):
            with self.subTest(focus=focus):
                self.focus = focus
                gesture = KeyboardGesture(87)
                self.execute(gesture)
                self.assertEqual("cancel", gesture.speechEffectWhenExecuted)

    def test_input_help_and_sleep_mode_are_not_changed(self):
        for mode in ("help", "sleep", "secure"):
            with self.subTest(mode=mode):
                self.input_core.manager.isInputHelpActive = mode == "help"
                self.app.sleepMode = mode == "sleep"
                self.modules["globalVars"].appArgs.secure = mode == "secure"
                gesture = KeyboardGesture(87)
                self.execute(gesture)
                self.assertEqual("cancel", gesture.speechEffectWhenExecuted)

    def test_non_keyboard_gestures_are_untouched(self):
        gesture = SimpleNamespace(vkCode=87, modifiers=(), speechEffectWhenExecuted="cancel")
        self.execute(gesture)
        self.assertEqual("cancel", gesture.speechEffectWhenExecuted)

    def test_secure_desktop_lock_screen_and_focus_sleep_mode_are_untouched(self):
        for context in ("desktop", "lock", "sleep"):
            with self.subTest(context=context):
                self.modules["utils"].security.isRunningOnSecureDesktop = lambda: context == "desktop"
                self.modules["winAPI"].sessionTracking.isLockScreenModeActive = lambda: context == "lock"
                self.focus.sleepMode = context == "sleep"
                gesture = KeyboardGesture(87)
                self.execute(gesture)
                self.assertEqual("cancel", gesture.speechEffectWhenExecuted)

    def test_existing_nvda_scripts_are_not_changed(self):
        gesture = KeyboardGesture(87)
        gesture.script = lambda: None
        self.execute(gesture)
        self.assertEqual("cancel", gesture.speechEffectWhenExecuted)
        self.assertTrue(gesture.shouldReportAsCommand)

    def test_focus_lookup_failure_falls_back_to_nvda_without_consuming_input(self):
        def unavailable():
            raise RuntimeError("focus no longer exists")

        self.api.getFocusObject = unavailable
        gesture = KeyboardGesture(87)
        self.execute(gesture)
        self.assertEqual("cancel", gesture.speechEffectWhenExecuted)

    def test_each_gesture_is_independent_after_alt_tab(self):
        first = KeyboardGesture(87)
        self.execute(first)
        self.assertIsNone(first.speechEffectWhenExecuted)
        self.foreground_pid = 456
        second = KeyboardGesture(87)
        self.execute(second)
        self.assertEqual("cancel", second.speechEffectWhenExecuted)

    def test_termination_unregisters_once_and_calls_base(self):
        self.assertEqual(1, len(self.decider.handlers))
        self.app.terminate()
        self.app.terminate()
        self.assertEqual([], self.decider.handlers)
        self.assertTrue(self.app.base_terminated)

    def test_driving_characters_do_not_enter_nvda_character_or_word_echo(self):
        for char in "wasdWASD":
            with self.subTest(char=char):
                forwarded = []
                self.app.event_typedCharacter(self.focus, lambda: forwarded.append(char), ch=char)
                self.assertEqual([], forwarded)

    def test_other_characters_and_other_app_objects_retain_echo(self):
        for char in ("g", " ", "\r", "ä", "wa"):
            with self.subTest(char=char):
                forwarded = []
                self.app.event_typedCharacter(self.focus, lambda: forwarded.append(char), ch=char)
                self.assertEqual([char], forwarded)
        forwarded = []
        self.app.event_typedCharacter(
            SimpleNamespace(appModule=object()), lambda: forwarded.append("w"), ch="w")
        self.assertEqual(["w"], forwarded)

    def test_driving_echo_is_not_changed_in_input_help_or_outside_foreground_game(self):
        for context in ("help", "background", "sleep", "secure"):
            with self.subTest(context=context):
                self.input_core.manager.isInputHelpActive = context == "help"
                self.foreground_pid = 456 if context == "background" else 123
                self.app.sleepMode = context == "sleep"
                self.modules["globalVars"].appArgs.secure = context == "secure"
                forwarded = []
                self.app.event_typedCharacter(self.focus, lambda: forwarded.append("w"), ch="w")
                self.assertEqual(["w"], forwarded)


if __name__ == "__main__":
    unittest.main()
