#!/usr/bin/env python3
"""Owner's Mac only. Sign a Studio output before making any release manifests."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import ssl
import struct
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
CONFIG = Path.home() / ".config/heliopause"
SETUP = "HeliopauseSetup.exe"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def candidate(folder, number, expected):
    # Take one snapshot. The Studio output may change while the owner signs.
    with (folder / SETUP).open("rb") as source:
        data = source.read((64 << 20) + 1)
    require(len(data) <= 64 << 20 and hashlib.sha256(data).hexdigest() == expected,
            "Installer does not match the Studio build log.")
    require(data.startswith(b"MZ") and len(data) >= 64, "Missing Windows header.")
    pe = struct.unpack_from("<I", data, 60)[0]
    # PE32+ optional header follows the signature and 20-byte COFF header.
    optional = pe + 24
    security = optional + 112 + 4 * 8
    require(data[pe:pe+6] == b"PE\0\0\x64\x86" and data[optional:optional+2] == b"\x0b\x02"
            and data[security:security+8] == bytes(8), "Expected an unsigned Windows x64 program.")
    require(f"HELIOPAUSE LAUNCHER {number} REAL;".encode() in data
            and b"https://dl.playheliopause.com" in data
            and all(key in data for key in (HERE / "release.pub").read_bytes().split()),
            "Wrong launcher number, build type, address or release keys.")
    return data


def sign(path, region, account, profile):
    require(re.fullmatch("[a-z0-9]+", region) and not region.startswith("http")
            and all(re.fullmatch("[A-Za-z0-9_-]+", value) for value in (account, profile)),
            "Check region, account and profile.")
    version = subprocess.check_output(["jsign", "--version"], text=True)
    match = re.search(r"Jsign (\d+)\.(\d+)", version)
    require(match and tuple(map(int, match.groups())) >= (7, 7), "Need Jsign 7.7 or later.")
    # Jsign reads file: passwords from the pipe. Never interpolate the bearer
    # token into argv, environment, a disk file or a diagnostic.
    token = subprocess.check_output([
        "az", "account", "get-access-token", "--resource", "https://codesigning.azure.net",
        "--query", "accessToken", "--output", "tsv", "--only-show-errors",
    ], stderr=subprocess.DEVNULL)
    require(len(token.split()) == 1, "Azure returned no usable token.")
    result = subprocess.run([
        "jsign", "--storetype", "TRUSTEDSIGNING", "--keystore", region + ".codesigning.azure.net",
        "--alias", account + "/" + profile, "--storepass", "file:/dev/stdin", "--alg", "SHA-256",
        "--tsmode", "RFC3161", "--tsaurl", "http://timestamp.acs.microsoft.com/", path,
    ], input=token, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    require(result.returncode == 0, "Jsign failed. Check Azure access, profile and timestamp service.")


def microsoft_root(folder):
    # Microsoft PKI lists this root for both Artifact Signing and its public TSA.
    # Pin the root only. Azure rotates the publisher certificate every few days.
    der = subprocess.check_output([
        "curl", "-fsS", "--max-time", "30",
        "https://www.microsoft.com/pkiops/certs/microsoft%20identity%20verification%20"
        "root%20certificate%20authority%202020.crt",
    ])
    require(hashlib.sha256(der).hexdigest() ==
            "5367f20c7ade0e2bca790915056d086b720c33c1fa2a2661acf787e3292e1270",
            "Unexpected Microsoft root certificate. Check the Microsoft PKI repository.")
    root = folder / "root.pem"
    root.write_text(ssl.DER_cert_to_PEM_cert(der))
    return root


def verify(path, roots, publisher):
    report = subprocess.check_output([
        "osslsigncode", "verify", "-CAfile", roots, "-TSA-CAfile", roots, "-in", path,
    ], text=True, stderr=subprocess.STDOUT)
    lines = report.splitlines()
    require("Signature verification: ok" in lines and "Number of verified signatures: 1" in lines
            and "Timestamp Server Signature verification: ok" in lines,
            "Expected one verified signature with a verified timestamp.")
    signer = re.search(r"^Signer's certificate:\s*-+\s*Signer #0:\s*Subject: (.+)$", report, re.M)
    require(signer, "Missing signer subject.")
    # Current osslsigncode uses RFC 2253. Older releases use /C=.../CN=...
    subject = signer[1]
    if subject.startswith("/"):
        names = re.findall(r"/CN=([^/]*)", subject)
    else:
        fields = re.split(r"(?<!\\)[,+]", subject)
        names = [field[3:] for field in fields if field.startswith("CN=")]
    require(names == [publisher],
            f"Unexpected publisher. Expected {publisher!r}, found {names or 'no CN'!r}.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("studio_output", type=Path)
    parser.add_argument("destination", type=Path, help="existing private folder for signed output")
    args = parser.parse_args()
    number = re.search(r'^version = "(\d+)\.', (HERE / "Cargo.toml").read_text(), re.M)[1]
    config = json.loads((CONFIG / "windows.json").read_text())
    publisher = config.get("publisher")
    require(isinstance(publisher, str) and publisher.strip(),
            "Set publisher to the exact validated name in windows.json.")
    destination = args.destination / SETUP
    require(not destination.exists(), "Choose a fresh destination for the signed launcher.")
    expected = input(f"Launcher {number} unsigned SHA-256 from the trusted Studio build log: ").strip()
    data = candidate(args.studio_output, number, expected)
    with tempfile.TemporaryDirectory(dir=args.destination.resolve()) as temp:
        roots = microsoft_root(Path(temp))
        path = Path(temp) / SETUP
        path.write_bytes(data)
        sign(path, config["region"], config["account"], config["profile"])
        verify(path, roots, publisher)
        signed = hashlib.sha256(path.read_bytes()).hexdigest()
        os.link(path, destination)  # Atomic, never replace an earlier candidate.
    print(f"Launcher {number}, {publisher}, timestamp verified. Signed SHA-256:")
    print(f"{signed}  {destination}")


if __name__ == "__main__":
    try:
        main()
    except subprocess.CalledProcessError as error:
        raise SystemExit(f"{error.cmd[0]} failed. No installer returned.")
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise SystemExit(str(error))
