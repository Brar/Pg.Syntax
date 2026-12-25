#!/bin/bash
# Can the library be trimmed and compiled ahead of time? Runs the program next to this file with the JIT, trimmed and as
# NativeAOT: check.sh <rid>. It fails if publishing says a warning, or if the three digests are not the same.
set -euo pipefail
rid=${1:?check.sh <rid>, for example win-x64}
cd "$(dirname "$0")/../.."
project=tests/Pg.Syntax.Publishing
out=artifacts/publishing

dotnet build "$project" -c Release
expected=$(dotnet run --project "$project" -c Release --no-build)
for form in trimmed aot; do
  rm -rf "${out:?}/$form"
  dotnet publish "$project" -c Release -r "$rid" --self-contained -p:Form=$form -o "$out/$form"
done

# The trimmer really has cut something out, or the comparison says nothing about it.
whole=$(wc -c < src/Pg.Syntax/bin/Release/net11.0/Pg.Syntax.dll)
cut=$(wc -c < "$out/trimmed/Pg.Syntax.dll")
if [ "$cut" -ge "$whole" ]; then echo "Pg.Syntax.dll was not trimmed: $cut of $whole bytes"; exit 1; fi

trimmed=$("$out/trimmed/Pg.Syntax.Publishing")
aot=$("$out/aot/Pg.Syntax.Publishing" --require-aot)
echo "JIT       $expected"
echo "trimmed   $trimmed ($cut of $whole bytes)"
echo "NativeAOT $aot"
if [ "$trimmed" != "$expected" ] || [ "$aot" != "$expected" ]; then echo "The answers are not the same."; exit 1; fi
