"""Local, process-bound readiness only; no speech, input or settings changes."""
import ctypes
from ctypes import wintypes
import os

import api
import core
import globalPluginHandler
import globalVars


_kernel = ctypes.WinDLL("kernel32", use_last_error=True)
_kernel.CreateEventW.argtypes = (ctypes.c_void_p, wintypes.BOOL, wintypes.BOOL, wintypes.LPCWSTR)
_kernel.CreateEventW.restype = wintypes.HANDLE
for _name in ("SetEvent", "ResetEvent", "CloseHandle"):
    _function = getattr(_kernel, _name)
    _function.argtypes = (wintypes.HANDLE,)
    _function.restype = wintypes.BOOL


class GlobalPlugin(globalPluginHandler.GlobalPlugin):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self._handle = None
        self._registered = False
        if globalVars.appArgs.secure:
            return
        self._handle = _kernel.CreateEventW(None, True, False, f"Local\\HaulCue.NvdaReady.v1.{os.getpid()}")
        if not self._handle:
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            if not _kernel.ResetEvent(self._handle):
                raise ctypes.WinError(ctypes.get_last_error())
            core.postNvdaStartup.register(self._on_started)
            self._registered = True
        except Exception:
            _kernel.CloseHandle(self._handle)
            self._handle = None
            raise

    def _on_started(self):
        if self._handle and api.getFocusObject() is not None:
            if not _kernel.SetEvent(self._handle):
                raise ctypes.WinError(ctypes.get_last_error())

    def terminate(self):
        try:
            if self._registered:
                core.postNvdaStartup.unregister(self._on_started)
                self._registered = False
        finally:
            if self._handle:
                _kernel.ResetEvent(self._handle)
                _kernel.CloseHandle(self._handle)
                self._handle = None
            super().terminate()
