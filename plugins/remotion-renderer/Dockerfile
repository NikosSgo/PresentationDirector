FROM node:20-slim

# chromium for Remotion headless rendering + ffmpeg for any ffprobe needs + Python for the worker
RUN apt-get -o Acquire::ForceIPv4=true update \
 && apt-get -o Acquire::ForceIPv4=true install -y \
    chromium \
    ffmpeg \
    python3 \
    python3-pip \
    python3-venv \
    --no-install-recommends \
 && rm -rf /var/lib/apt/lists/*

WORKDIR /app

# Node.js dependencies (layer cached separately — changes rarely)
COPY package.json ./
RUN npm install

# Python virtual environment
COPY requirements.txt ./
RUN python3 -m venv /venv && /venv/bin/pip install --no-cache-dir -r requirements.txt

# Application code
COPY renderer/ ./renderer/
COPY codegen.py worker.py plugin.json director_telemetry.py ./

ENV PUPPETEER_EXECUTABLE_PATH=/usr/bin/chromium
ENV PATH="/venv/bin:$PATH"
ENV NODE_ENV=production
ENV PYTHONUNBUFFERED=1

CMD ["python3", "-u", "worker.py"]
