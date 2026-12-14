#!/usr/bin/env bash
# Build and test a candidate without changing the live release or database.
set -euo pipefail
release=${1:?release required}
archive=${2:?archive required}
expected_sha=${3:?archive SHA256 required}
[[ "$release" =~ ^[a-zA-Z0-9._-]{1,70}$ ]] || exit 1
[[ "$archive" == /home/ubuntu/aio-*.tar.gz && -f "$archive" ]] || exit 1
[[ "$expected_sha" =~ ^[a-fA-F0-9]{64}$ ]] || exit 1
printf '%s  %s\n' "$expected_sha" "$archive" | sha256sum --check --status
exec 8>/opt/aio-release.lock
flock -n 8 || { echo 'Another release is active'; exit 1; }
umask 077
stage="/home/ubuntu/aio-candidate-$release"
if [[ -d "$stage" ]]; then
    [[ -f "$stage/source.sha256" && "$(cat "$stage/source.sha256")" == "$expected_sha" ]] || { echo 'Candidate directory belongs to a different archive'; exit 1; }
else
    mkdir -m 700 "$stage"
    tar -xzf "$archive" -C "$stage"
    printf '%s' "$expected_sha" > "$stage/source.sha256"
fi
cd "$stage"
for service in api agent web scraper; do
    echo "Building candidate $service:$release"
    docker build --progress=plain -f "deploy/Dockerfile.$service" -t "aio-finder-$service:$release" .
done
echo 'Running isolated PostgreSQL and HTTP acceptance; production data is not used'
checks=()
[[ ${4:-} != --sales-ai ]] || checks+=(--sales-ai)
AIO_VERIFY_RELEASE="$release" AIO_VERIFY_DEPLOY_DIR=/opt/aio-finder/deploy python3 -u deploy/verify-isolated.py "${checks[@]}"
printf '%s\n' "$release" > candidate-verified.txt
echo "Candidate $release passed. Production has not been switched."
