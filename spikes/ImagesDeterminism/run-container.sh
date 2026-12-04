#!/bin/sh
# usage: run-container.sh <platform> <sdk-image> <label>   (run from repo root)
docker run --rm --platform "$1" -v "$PWD:/w" -w /w/spikes/ImagesDeterminism "$2" sh -c "
  dotnet publish -c Release -o /tmp/p >/tmp/b.log 2>&1 || tail -5 /tmp/b.log
  dotnet /tmp/p/ImagesDeterminism.dll ../../tests/Fixtures/Images out/$3.tsv >/dev/null; head -1 out/$3.tsv"
