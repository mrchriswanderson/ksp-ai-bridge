#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/ksp-headless/Dockerfile
# Version: 1.0.0
# Changed: 2026-12-05 4:17:43 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   The image for step M0 of CustomCodeDoc/reference/lmp-master-ksp.md: does KSP 1.12.5's
#   Linux build run without graphics (-batchmode -nographics)? Ubuntu 22.04, x86_64 only
#   (KSP has no arm64 build), with the libraries Unity 2019.4's Linux player loads and a
#   virtual display (xvfb) for the fallback. The game is never in the image: its folder is
#   mounted at /ksp (see README.md here). Build and run steps: README.md.
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
FROM ubuntu:22.04
ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends \
      libgl1 libglu1-mesa libegl1 libx11-6 libxcursor1 libxrandr2 libxi6 libxinerama1 libxext6 libxss1 \
      libgtk-3-0 libasound2 libpulse0 libudev1 xvfb xauth ca-certificates procps \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /ksp
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-05 - 1.0.0: First version (Chris: "Can we test the install of KSP in docker with the
#              -batchmode -nographics"). Tried in Docker on the Mac: every library found, Unity
#              started headless, then Mono aborted under Rosetta for Linux; the next try is a
#              native x86_64 Linux machine.
#-------------------------------------------------------------------------------------/
