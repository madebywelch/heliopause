# Use host networking for loopback. Mount the gallery at /gallery and a
# writable state directory at /data. Uploads need write access to /gallery/media.
FROM python:3.13-alpine
COPY serve.py heliosphere.py /
USER 65534:65534
ENTRYPOINT ["python3","-B","/serve.py"]
CMD ["--root","/gallery","--notes","/data/feedback.json"]
