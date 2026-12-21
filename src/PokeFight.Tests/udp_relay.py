"""Loopback-only smoke fixture: delay each datagram by 30 ms, drop one per 100 in each direction."""
import heapq
import select
import socket
import sys
import time
from pathlib import Path

server = ('127.0.0.1', int(sys.argv[1]))
folder = Path(sys.argv[2])
sockets = [socket.socket(socket.AF_INET, socket.SOCK_DGRAM) for _ in range(2)]
clients = {}
counts = [0]*4
drops = [0]*4
pending = []
for sock in sockets:
    sock.bind(('127.0.0.1', 0))
(folder/'ports').write_text(' '.join(str(s.getsockname()[1]) for s in sockets))
end = time.monotonic() + 65
sequence = 0
while time.monotonic() < end:
    while pending and pending[0][0] <= time.monotonic():
        _, _, sock, target, data = heapq.heappop(pending)
        sock.sendto(data, target)
    timeout = max(0, pending[0][0]-time.monotonic()) if pending else .1
    for sock in select.select(sockets, [], [], timeout)[0]:
        try:
            data, addr = sock.recvfrom(65535)
        except ConnectionResetError:
            continue
        if addr == server:
            target = clients[sock]
        else:
            if clients.setdefault(sock, addr) != addr:
                continue
            target = server
        index = sockets.index(sock)*2 + int(addr == server)
        counts[index] += 1
        if counts[index] % 100 == 37:
            drops[index] += 1
        else:
            sequence += 1
            heapq.heappush(pending, (time.monotonic()+.030,sequence,sock,target,data))
        if sum(counts) % 100 == 0:
            print('60ms RTT, 1% loss per direction', counts, 'dropped', drops, flush=True)
