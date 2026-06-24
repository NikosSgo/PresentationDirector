FROM python:3.12-slim

RUN apt-get -o Acquire::ForceIPv4=true update \
    && apt-get -o Acquire::ForceIPv4=true install -y --no-install-recommends \
    ffmpeg \
    espeak-ng \
    wget \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt
# Silero TTS (бесплатный офлайн нейро-голос, провайдер "silero"): CPU-torch + numpy.
# Тяжёлая зависимость, но билдится один раз; инференс на CPU ~реалтайм.
RUN pip install --no-cache-dir --index-url https://download.pytorch.org/whl/cpu torch \
    && pip install --no-cache-dir numpy
# Модель русского голоса v4_ru запекаем в образ, чтобы не качать в рантайме.
RUN mkdir -p /app/models \
    && wget -q -O /app/models/v4_ru.pt https://models.silero.ai/models/tts/ru/v4_ru.pt

COPY worker.py plugin.json director_telemetry.py .

ENV WORKER_ID=""
ENV WORKER_NAME="director-ai"

ENTRYPOINT ["python", "-u", "worker.py"]
