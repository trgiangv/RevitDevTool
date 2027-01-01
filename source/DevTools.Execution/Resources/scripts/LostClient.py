"""Run after pydevd listens, in IronPython (pydevd 2.8) and in CPython (pydevd inside debugpy).

A client that closes the socket without a DAP disconnect request leaves a
stopped script stopped. That script holds the host's UI thread, so the host
hangs. Treat the closed socket as a disconnect: drop breakpoints and resume.
"""

from _pydevd_bundle.pydevd_api import PyDevdAPI
from _pydevd_bundle.pydevd_comm import ReaderThread


def _resume_on_close(orig_closed):
    def on_socket_closed(reader):
        orig_closed(reader)
        if reader.py_db.reader is reader:
            PyDevdAPI().request_disconnect(reader.py_db, resume_threads=True)

    return on_socket_closed


ReaderThread._terminate_on_socket_close = _resume_on_close(ReaderThread._terminate_on_socket_close)
