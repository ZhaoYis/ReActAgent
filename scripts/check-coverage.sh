#!/usr/bin/env bash
#
# 覆盖率门禁：运行单元测试并按项目校验行覆盖率。
#
# 阈值定义在 scripts/check_coverage.py 的 THRESHOLDS 中：
#   Abstractions ≥ 85%、Core/OpenAI/Tools ≥ 80%、Mcp ≥ 60%。
#   Cli 是演示宿主（主体是依赖装配），不纳入阈值判定。
#
# 依赖：dotnet SDK、python3。覆盖率数据由 coverlet.collector 生成。

set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
RESULTS="${ROOT}/TestResults/coverage"
THRESHOLD_SCRIPT="${ROOT}/scripts/check_coverage.py"

rm -rf "$RESULTS"

echo "==> 运行单元测试并采集覆盖率"
dotnet test "${ROOT}/tests/ReActAgent.Tests" \
    --collect:"XPlat Code Coverage" \
    --results-directory "$RESULTS" \
    || exit 1

REPORTS=()
while IFS= read -r report; do
    REPORTS+=("$report")
done < <(find "$RESULTS" -name "coverage.cobertura.xml")

if [ "${#REPORTS[@]}" -eq 0 ]; then
    echo "未找到覆盖率报告，无法校验阈值。" >&2
    exit 2
fi

echo "==> 校验覆盖率阈值"
python3 "$THRESHOLD_SCRIPT" "${REPORTS[@]}"
