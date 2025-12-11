"""NVDA lifecycle and Windows event boundaries, without loading real NVDA."""
import importlib.util
import os
from pathlib import Path
import sys
import types
import unittest
from unittest.mock import patch

SOURCE = Path(__file__).resolve().parents[2] / "nvda/haulcueDrivingKeys/globalPlugins/haulcueStartup.py"


class StartupReadyTests(unittest.TestCase):
    def load_plugin(self, secure=False, focus=True):
        handlers = []
        event = types.SimpleNamespace(register=handlers.append, unregister=handlers.remove)
        calls = []
        class Function:
            def __init__(self, name, result): self.name, self.result = name, result
            def __call__(self, *args): calls.append((self.name, args)); return self.result
        kernel = types.SimpleNamespace(**{name: Function(name, result) for name, result in
            (("CreateEventW", 123), ("SetEvent", 1), ("ResetEvent", 1), ("CloseHandle", 1))})
        class Base:
            def __init__(self, *args, **kwargs): pass
            def terminate(self): pass
        modules = {"core": types.SimpleNamespace(postNvdaStartup=event),
                   "globalPluginHandler": types.SimpleNamespace(GlobalPlugin=Base),
                   "globalVars": types.SimpleNamespace(appArgs=types.SimpleNamespace(secure=secure)),
                   "api": types.SimpleNamespace(getFocusObject=lambda: object() if focus else None)}
        with patch.dict(sys.modules, modules), patch("ctypes.WinDLL", return_value=kernel, create=True):
            spec = importlib.util.spec_from_file_location("haulcueStartup", SOURCE)
            module = importlib.util.module_from_spec(spec)
            spec.loader.exec_module(module)
        return module, handlers, calls, event

    def test_event_is_signalled_only_after_startup_and_reset_on_termination(self):
        module, handlers, calls, _ = self.load_plugin()
        plugin = module.GlobalPlugin()
        self.assertEqual(1, len(handlers))
        self.assertEqual([("CreateEventW", (None, True, False,
            f"Local\\HaulCue.NvdaReady.v1.{os.getpid()}")), ("ResetEvent", (123,))], calls)
        handlers[0]()
        self.assertEqual(("SetEvent", (123,)), calls[-1])
        plugin.terminate()
        self.assertEqual([], handlers)
        self.assertEqual([("ResetEvent", (123,)), ("CloseHandle", (123,))], calls[-2:])
        self.assertEqual(5, len(calls))

    def test_secure_nvda_never_publishes_readiness(self):
        module, handlers, calls, _ = self.load_plugin(secure=True)
        plugin = module.GlobalPlugin()
        plugin.terminate()
        self.assertEqual([], handlers)
        self.assertEqual([], calls)

    def test_startup_without_focus_does_not_signal(self):
        module, handlers, calls, _ = self.load_plugin(focus=False)
        plugin = module.GlobalPlugin()
        handlers[0]()
        self.assertNotIn("SetEvent", [name for name, _ in calls])
        plugin.terminate()

    def test_failed_registration_closes_event(self):
        module, _, calls, event = self.load_plugin()
        def fail(handler): raise RuntimeError("registration failed")
        event.register = fail
        with self.assertRaisesRegex(RuntimeError, "registration failed"):
            module.GlobalPlugin()
        self.assertEqual(("CloseHandle", (123,)), calls[-1])

    def test_failed_unregister_still_resets_and_closes_event(self):
        module, _, calls, event = self.load_plugin()
        plugin = module.GlobalPlugin()
        def fail(handler): raise RuntimeError("unregister failed")
        event.unregister = fail
        with self.assertRaisesRegex(RuntimeError, "unregister failed"):
            plugin.terminate()
        self.assertEqual([("ResetEvent", (123,)), ("CloseHandle", (123,))], calls[-2:])


if __name__ == "__main__": unittest.main()
