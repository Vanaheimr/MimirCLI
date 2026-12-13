#!/bin/bash
#
# Pull this repository and its libraries, and build everything - the web
# frontend in libs/Mimir/Frontend included, which needs Node.js 22 or later.

set -e

cd "$(dirname "$0")"

git pull
git submodule update --init --recursive
dotnet build MimirCLI.slnx
