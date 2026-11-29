#!/usr/bin/env bash
set -euo pipefail

cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."

pack_args=(--configuration Release)
if [[ ${GITHUB_REF_TYPE:-} == tag && ${GITHUB_REF_NAME:-} == v* ]]; then
  tag=$GITHUB_REF_NAME
  number='(0|[1-9][0-9]*)'
  version_tag="^v$number\\.$number\\.$number(-[0-9A-Za-z-]+(\\.[0-9A-Za-z-]+)*)?$"
  if [[ ! $tag =~ $version_tag ]]; then
    printf 'Use a release tag such as v1.0.0 or v1.0.0-rc.1. Received %s\n' "$tag" >&2
    exit 1
  fi
  pack_args+=(-p:PackageVersion="${tag#v}")
elif [[ -n ${GITHUB_RUN_ID:-} ]]; then
  pack_args+=(--version-suffix "ci.${GITHUB_RUN_ID}.${GITHUB_RUN_ATTEMPT:-1}")
fi

dotnet pack src/WfdbCsharpWrapper/WfdbCsharpWrapper.csproj --output artifacts/nuget "${pack_args[@]}"
