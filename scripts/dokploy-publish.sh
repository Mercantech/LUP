#!/usr/bin/env bash
# Publish only the validated Compose files. Never add the source checkout or .env.
set -euo pipefail
out=${1:?missing release folder}
branch=mags/dokploy-lup
test "$GITHUB_REF" = refs/heads/main
test "$(git rev-parse HEAD)" = "$GITHUB_SHA"

tree=$(
  for file in docker-compose.production.yml docker-compose.yml; do
    blob=$(git hash-object -w "$out/$file")
    printf '100644 blob %s\t%s\n' "$blob" "$file"
  done | git mktree
)

# A separate root keeps even the first checkout free of application assets.
parents=()
remote=$(git ls-remote --heads origin "refs/heads/$branch")
if [[ -n "$remote" ]]; then
  git fetch --no-tags --depth=1 origin "refs/heads/$branch"
  parents=(-p "$(git rev-parse FETCH_HEAD)")
fi

# Mirror the original author and title in the Dokploy deployment list.
export GIT_AUTHOR_NAME GIT_AUTHOR_EMAIL GIT_COMMITTER_NAME GIT_COMMITTER_EMAIL
GIT_AUTHOR_NAME=$(git show -s --format=%an "$GITHUB_SHA")
GIT_AUTHOR_EMAIL=$(git show -s --format=%ae "$GITHUB_SHA")
GIT_COMMITTER_NAME=$(git show -s --format=%cn "$GITHUB_SHA")
GIT_COMMITTER_EMAIL=$(git show -s --format=%ce "$GITHUB_SHA")
subject=$(git show -s --format=%s "$GITHUB_SHA")
release=$(git commit-tree "$tree" "${parents[@]}" -m "$subject" -m "Source: $GITHUB_SHA")

head=$(git ls-remote --exit-code origin refs/heads/main | cut -f1)
if [[ "$head" != "$GITHUB_SHA" ]]; then
  echo "A newer main commit supersedes $GITHUB_SHA. Leaving production untouched."
  exit 0
fi
git push origin "$release:refs/heads/$branch"
echo "Published $GITHUB_SHA as $release on $branch"
