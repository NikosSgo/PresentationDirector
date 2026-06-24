FROM python:3.12-slim

# Use static ffmpeg to avoid libvpl / GLIBCXX version conflicts.
# Primary source (johnvansickle) is occasionally down/rate-limited, which fails
# the build; retry on transient HTTP errors and fall back to the BtbN GitHub
# release (CDN-backed) so the build doesn't depend on a single flaky host.
RUN apt-get -o Acquire::ForceIPv4=true update \
    && apt-get -o Acquire::ForceIPv4=true install -y --no-install-recommends wget xz-utils ca-certificates \
    && ( \
        wget -qO /tmp/ffmpeg.tar.xz --tries=5 --timeout=30 --retry-connrefused \
            --retry-on-http-error=429,500,502,503,504 \
            "https://johnvansickle.com/ffmpeg/releases/ffmpeg-release-amd64-static.tar.xz" \
        && tar -xJf /tmp/ffmpeg.tar.xz -C /tmp \
        && mv /tmp/ffmpeg-*-amd64-static/ffmpeg /usr/local/bin/ffmpeg \
    ) || ( \
        echo "johnvansickle unavailable, falling back to BtbN GitHub release" \
        && wget -qO /tmp/ffmpeg.tar.xz --tries=5 --timeout=30 --retry-connrefused \
            --retry-on-http-error=429,500,502,503,504 \
            "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-linux64-gpl.tar.xz" \
        && tar -xJf /tmp/ffmpeg.tar.xz -C /tmp \
        && mv /tmp/ffmpeg-*-linux64-gpl/bin/ffmpeg /usr/local/bin/ffmpeg \
    ) \
    && chmod +x /usr/local/bin/ffmpeg \
    && /usr/local/bin/ffmpeg -version \
    && rm -rf /tmp/ffmpeg* \
    && apt-get remove -y --auto-remove wget xz-utils \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY pyproject.toml README.md ./
COPY app ./app
COPY director_mcp ./director_mcp

RUN pip install --no-cache-dir --default-timeout=180 .

EXPOSE 8010

CMD ["uvicorn", "app.main:app", "--host", "0.0.0.0", "--port", "8010"]
