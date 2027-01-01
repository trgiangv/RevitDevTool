import builtins
import os
import sys


def custom_print(*args, sep=" ", end="\n", file=None, flush=False):
    if file is not None:
        custom_print.native(*args, sep=sep, end=end, file=file, flush=flush)
        return

    log_func = getattr(builtins, "__log_func__", None)
    if log_func is None:
        return

    sep = " " if sep is None else sep
    end = "\n" if end is None else end
    has_complex = any(not isinstance(a, (str, int, float, bool, type(None))) for a in args)
    if len(args) == 1 or (has_complex and sep == " "):
        for arg in args:
            log_func(arg)
        if end and end != "\n":
            log_func(end)
        return

    log_func(sep.join(str(arg) for arg in args) + end)


custom_print.native = getattr(builtins.print, "native", builtins.print)


class LogStream(object):
    encoding = "utf-8"

    def __init__(self):
        self._buffer = []

    def isatty(self):
        return False

    def writable(self):
        return True

    def write(self, text):
        self._buffer.append(text)
        if "\n" in text:
            self.flush()
        return len(text)

    def writelines(self, lines):
        for line in lines:
            self.write(line)

    def flush(self):
        text = "".join(self._buffer).rstrip()
        self._buffer = []
        log_func = getattr(builtins, "__log_func__", None)
        if text and log_func is not None:
            log_func(text)


def _enter():
    return sys.stdout, sys.stderr, builtins.print, os.getcwd()


def _exit(state):
    for stream in state[:2]:
        if isinstance(stream, LogStream):
            stream.flush()
    sys.stdout, sys.stderr, builtins.print = state[:3]
    if os.path.isdir(state[3]):
        os.chdir(state[3])


if not hasattr(sys, "__devtool__"):
    sys.__devtool__ = {}
sys.__devtool__.update(enter=_enter, exit=_exit, print=custom_print.native)

if not getattr(sys, "__pytest_running__", False):
    builtins.print = custom_print
    sys.stdout = LogStream()
    sys.stderr = LogStream()
