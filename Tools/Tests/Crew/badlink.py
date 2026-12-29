"""A bad network for real players. One TCP hop on loopback with faults that can change while it runs.

TCP never loses bytes, so loss is a pause: the lost chunk and everything behind it wait for a resend.
"""
import collections
import random
import socket
import threading
import time


def ordered_arrival(last, at, size, rate):
    """A delayed chunk holds every later byte, including on a capped line."""
    return max(last, at) + (size / rate if rate else 0)


class BadLink:
    """Accepts on its own port and forwards to target. Times are in seconds, each way."""

    def __init__(self, target, delay=0.0, jitter=0.0, loss=0.0, retry=.2, rate=0, seed=1):
        self.target, self.delay, self.jitter, self.loss, self.retry, self.rate = target, delay, jitter, loss, retry, rate
        self.held_until = 0.0
        self.corrupt = None
        self.random = random.Random(seed)
        self.carried = {'up': 0, 'down': 0}
        self.pairs = []
        self.server = socket.create_server(('127.0.0.1', 0))
        self.port = self.server.getsockname()[1]
        threading.Thread(target=self.accept, daemon=True).start()

    def stall(self, seconds):
        self.held_until = time.monotonic() + seconds

    def damage(self, way='up'):
        """Flip bits in the next chunk going that way."""
        self.corrupt = way

    def cut(self):
        for pair in self.pairs:
            for end in pair:
                end.close()
        self.pairs = []

    def away(self, seconds):
        """The line is gone for a while, as when a router starts again. New calls get no answer until then."""
        self.stall(seconds)
        self.cut()

    def close(self):
        self.server.close()
        self.cut()

    def accept(self):
        while True:
            try:
                near, _ = self.server.accept()
            except OSError:
                return
            try:
                far = socket.create_connection(self.target, timeout=5)
            except OSError:
                near.close()
                continue
            far.settimeout(None)
            for end in (near, far):
                end.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            self.pairs.append((near, far))
            self.pump(near, far, 'up')
            self.pump(far, near, 'down')

    def pump(self, source, sink, way):
        flying = collections.deque()
        ready = threading.Condition()

        def read():
            last = 0.0
            while True:
                try:
                    data = source.recv(4096)
                except OSError:
                    data = b''
                now = time.monotonic()
                at = now + self.delay + self.jitter * self.random.random()
                if self.loss and self.random.random() < self.loss:
                    at += self.retry
                last = ordered_arrival(last, at, len(data), self.rate)
                if data and self.corrupt == way:
                    self.corrupt = None
                    data = bytes(b ^ 0xff for b in data)
                with ready:
                    flying.append((last, data))
                    ready.notify()
                if not data:
                    return

        def write():
            while True:
                with ready:
                    while not flying:
                        ready.wait()
                    at, data = flying.popleft()
                while True:
                    wait = max(at, self.held_until) - time.monotonic()
                    if wait <= 0:
                        break
                    time.sleep(min(wait, .05))
                try:
                    if not data:
                        sink.shutdown(socket.SHUT_WR)
                        return
                    sink.sendall(data)
                    self.carried[way] += len(data)
                except OSError:
                    return

        for task in (read, write):
            threading.Thread(target=task, daemon=True).start()


def settings(text):
    """'delay=.1,jitter=.02,loss=.01' from the environment, one way each."""
    values = dict(item.split('=') for item in text.split(',') if item)
    unknown = values.keys() - {'delay', 'jitter', 'loss', 'retry', 'rate', 'seed'}
    if unknown:
        raise ValueError(f'Unknown link settings {sorted(unknown)}')
    return {key: float(value) for key, value in values.items()}
