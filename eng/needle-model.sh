#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
lock=../needle-cs/tools/ref.lock
model=../needle-cs/ref/hf/needle3.cact
revision=$(awk '$1=="revision" && $2=="needle3" {print $3}' "$lock")
digest=$(awk '$1=="file" && $4=="needle3" && $5=="needle3.cact" && $6=="hf/needle3.cact" {print $2}' "$lock")
[[ $revision =~ ^[0-9a-f]{40}$ && $digest =~ ^[0-9a-f]{64}$ ]]
if [[ ! -f $model ]]; then
  mkdir -p "$(dirname "$model")"
  staged=$(mktemp "$model.XXXXXX")
  trap 'rm -f "$staged"' EXIT
  curl --fail --location --retry 3 "https://huggingface.co/Cactus-Compute/needle3/resolve/$revision/needle3.cact" -o "$staged"
  echo "$digest  $staged" | sha256sum --check
  mv "$staged" "$model"
fi
echo "$digest  $model" | sha256sum --check

export BOND_REQUIRE_NEEDLE=1 NEEDLE_TIER=avx2 DOTNET_EnableAVX512F=0
echo "Needle $revision SHA256 $digest tier $NEEDLE_TIER"
results=$(mktemp -d)
trap 'rm -rf "$results"' EXIT
dotnet test tests/Bond.Integration.Tests -c Release --no-build --filter Category=NeedleModel \
  --logger 'console;verbosity=detailed' --logger 'trx;LogFileName=model.trx' --results-directory "$results"
python3 - "$results/model.trx" <<'PY'
import sys
import xml.etree.ElementTree as ET

expected = {
    "Bond.Integration.Tests.NeedleReplyConfirmTests.BothLegoSchemasLeaveRoomInNeedlesContextForTheLongestQueryAndFullBudgets",
    "Bond.Integration.Tests.NeedleReplyConfirmTests.LegoPlayerSchemaAtFullRetrievalPicksTheRightVerb",
    "Bond.Integration.Tests.NeedleReplyConfirmTests.Needle3CalibrationSetLandsOnTheMeasuredSideOfTheAskThreshold",
    "Bond.Integration.Tests.NeedleReplyConfirmTests.RealNeedleModelReplyFlowsThroughBondWhenTheModelIsPresent",
    "Bond.Integration.Tests.SpokenTargetsWithNeedleTests.NamesTheSentenceSaysCorrectMyTargetAndNeverFlipARightCall",
}
cases = ET.parse(sys.argv[1]).findall("./{*}Results/{*}UnitTestResult")
passed = {case.get("testName") for case in cases if case.get("outcome") == "Passed"}
if passed != expected or len(cases) != len(expected):
    sys.exit(f"Needle model suite missing {sorted(expected - passed)}, got {len(cases)} results")
PY
