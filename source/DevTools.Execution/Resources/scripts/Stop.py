import threading
import time

GRACE_S = 2.0


def _stop_waiting() -> None:
    deadline = time.monotonic() + GRACE_S
    own = (threading.main_thread(), threading.current_thread())
    left = [thread for thread in threading.enumerate() if not thread.daemon and thread not in own]
    for thread in left:
        thread.join(max(0.0, deadline - time.monotonic()))
    if any(thread.is_alive() for thread in left):
        threading._shutdown = lambda: None


_stop_waiting()
