FROM python:3.12-slim

RUN apt-get -o Acquire::ForceIPv4=true update \
    && apt-get -o Acquire::ForceIPv4=true install -y --no-install-recommends \
    ffmpeg \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt

COPY worker.py transcript.py plugin.json director_telemetry.py .

ENV WORKER_ID=""
ENV WORKER_NAME="media-transform"

ENTRYPOINT ["python", "-u", "worker.py"]
