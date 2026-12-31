FROM debian:12

ENV DEBIAN_FRONTEND=noninteractive \
    LANG=C.UTF-8 \
    LC_ALL=C.UTF-8 \
    PYTHONUNBUFFERED=1

RUN apt-get update && apt-get install -y --no-install-recommends \
    build-essential ca-certificates curl git meson ninja-build pkg-config \
    libass-dev libfontconfig1-dev libfreetype-dev libharfbuzz-dev libfribidi-dev \
    libpng-dev zlib1g-dev libimagequant-dev libunibreak-dev libglib2.0-dev \
    python3 libpython3.11 libtbb12 python3-dev python3-venv python3-pip patchelf file unzip xz-utils \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /src
COPY . /src/fnos
WORKDIR /src/fnos
RUN bash tools/build-native.sh

# The resulting toolchain is copied out by build.sh; this image is only a builder.
CMD ["bash", "-lc", "ls -l package/app/tools && ldd package/app/tools/ass2bdnxml || true"]
