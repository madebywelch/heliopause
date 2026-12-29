"""Emit CREW_MOVEMENT for the player. Virtual ticks of 1/3000 s divide both 15 and 60 Hz."""
import struct

from badlink import ordered_arrival

HZ, STEP, DELAY, RETRY = 3000, 200, 90, 600
HELD = 15
POSE = struct.Struct('<Ifff')
# GroundRecord.Write, one scar in each successive slot on world zero.
GROUND = struct.Struct('<BBiihhhhHBIHH')
edits = {n: GROUND.pack(0, 4, n*100, 0, 25, 0, 0, 0, 100, 255, n, 0, i)
         for i, n in enumerate((10, HELD, 16, 22))}


def pose(n):
    return POSE.pack(n, n/15, 0, 0)


def tcp():
    last = size = 0
    arrivals = []
    ground = bytearray()
    repair = None
    for n in range(45):
        chunk = bytearray()
        for data in (pose(n), edits.get(n)):
            if data:
                chunk += struct.pack('>I', len(data)) + data
        size += len(chunk)
        at = n*STEP + DELAY + (RETRY if n == HELD else 0)
        last = ordered_arrival(last, at, len(chunk), 0)
        while chunk:
            length, = struct.unpack_from('>I', chunk)
            data = chunk[4:4+length]
            del chunk[:4+length]
            if length == POSE.size:
                arrivals.append((last, data))
            else:
                ground.extend(data)
                if n == HELD:
                    repair = last
    return arrivals, ground, size, repair


def endpoints():
    import datetime
    from aioquic.quic.configuration import QuicConfiguration
    from aioquic.quic.connection import QuicConnection
    from aioquic.quic.packet import pull_quic_header
    from aioquic.buffer import Buffer
    from cryptography import x509
    from cryptography.hazmat.primitives import hashes, serialization
    from cryptography.hazmat.primitives.asymmetric import ec

    key = ec.generate_private_key(ec.SECP256R1())
    name = x509.Name([x509.NameAttribute(x509.NameOID.COMMON_NAME, 'localhost')])
    now = datetime.datetime.now(datetime.timezone.utc)
    cert = (x509.CertificateBuilder().subject_name(name).issuer_name(name).public_key(key.public_key())
            .serial_number(1).not_valid_before(now-datetime.timedelta(minutes=1))
            .not_valid_after(now+datetime.timedelta(hours=1))
            .add_extension(x509.SubjectAlternativeName([x509.DNSName('localhost')]), critical=False)
            .sign(key, hashes.SHA256()))
    guest = QuicConnection(configuration=QuicConfiguration(
        is_client=True, server_name='localhost', max_datagram_frame_size=1200,
        cadata=cert.public_bytes(serialization.Encoding.PEM)))
    guest.connect(('127.0.0.1', 4433), now=0)
    initial, _ = guest.datagrams_to_send(now=0)[0]
    header = pull_quic_header(Buffer(data=initial))
    host = QuicConnection(configuration=QuicConfiguration(
        is_client=False, certificate=cert, private_key=key, max_datagram_frame_size=1200),
        original_destination_connection_id=header.destination_cid)
    host.receive_datagram(initial, ('127.0.0.1', 5000), now=0)
    return host, guest


def quic():
    from collections import defaultdict
    from aioquic.quic.events import DatagramFrameReceived, StreamDataReceived

    host, guest = endpoints()
    flying = defaultdict(list)
    arrivals = []
    ground = bytearray()
    repair = None
    size = 0
    # One second for TLS. Drive both endpoints, including ACKs, pacing and loss recovery.
    for tick in range(-HZ, 4*HZ):
        now = (tick+HZ)/HZ
        for peer, packet, source in flying.pop(tick, ()):
            peer.receive_datagram(packet, source, now=now)
        for peer in (host, guest):
            timer = peer.get_timer()
            if timer is not None and timer <= now:
                peer.handle_timer(now=now)
            while event := peer.next_event():
                if isinstance(event, DatagramFrameReceived):
                    arrivals.append((tick, event.data))
                elif isinstance(event, StreamDataReceived):
                    ground.extend(event.data)
                    if repair is None and len(ground) >= 2*GROUND.size:
                        repair = tick
        if 0 <= tick < 3*HZ and tick % STEP == 0:
            n = tick//STEP
            host.send_datagram_frame(pose(n))
            if n in edits:
                host.send_stream_data(3, edits[n])
        for sender, receiver, port in ((host, guest, 4433), (guest, host, 5000)):
            for packet, _ in sender.datagrams_to_send(now=now):
                if tick >= 0:
                    size += len(packet)
                late = sender is host and tick == HELD*STEP
                flying[tick+DELAY+(RETRY if late else 0)].append((receiver, packet, ('127.0.0.1', port)))
    return arrivals, ground, size, repair


def trace(run):
    arrivals, ground, size, repair = run()
    assert ground == b''.join(edits.values())
    assert sorted(data for _, data in arrivals) == sorted(map(pose, range(45)))
    return ','.join([str(size), str(repair), ground.hex(), *(f'{tick}:{data.hex()}' for tick, data in arrivals)])


if __name__ == '__main__':
    print(trace(tcp) + '|' + trace(quic))
