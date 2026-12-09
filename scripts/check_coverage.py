#!/usr/bin/env python3
"""汇总 coverlet 生成的 cobertura 报告，并按项目校验覆盖率阈值。

用法：
    python3 scripts/check_coverage.py <cobertura.xml 路径>...

阈值定义在 THRESHOLDS 中，按项目名精确匹配；未列入的项目只统计不校验。
"""

import sys
import xml.etree.ElementTree as ET
from collections import defaultdict

# 项目名 -> 最低行覆盖率（百分比）
#
# 只对实现层设定阈值：Cli 是演示宿主，主体是依赖装配而非可测试的业务逻辑，
# 因此不纳入阈值判定（它在报告中仍会出现，但标记为“无阈值”）。
THRESHOLDS = {
    "ReActAgent.Abstractions": 85.0,
    "ReActAgent.Core": 80.0,
    "ReActAgent.OpenAI": 80.0,
    "ReActAgent.Tools": 80.0,
    "ReActAgent.Mcp": 60.0,
    "ReActAgent.HttpApi": 80.0,
}


def summarize(path):
    """统计单个 cobertura 文件中各项目的行覆盖率。

    :param path: cobertura 文件路径。
    :return: 项目名到 (命中行数, 总行数) 的映射。
    """
    tree = ET.parse(path)
    result = defaultdict(lambda: [0, 0])

    for package in tree.getroot().iter("package"):
        name = package.get("name")
        for line in package.iter("line"):
            hit = 1 if int(line.get("hits")) > 0 else 0
            result[name][0] += hit
            result[name][1] += 1

    return result


def main(argv):
    """校验覆盖率并输出报告。

    :param argv: 命令行参数，期望为 cobertura 文件路径列表。
    :return: 进程退出码，全部达标为 0，否则为 1。
    """
    if len(argv) < 2:
        print("用法：check_coverage.py <cobertura.xml>...", file=sys.stderr)
        return 2

    total = defaultdict(lambda: [0, 0])

    for path in argv[1:]:
        for name, (hit, count) in summarize(path).items():
            total[name][0] += hit
            total[name][1] += count

    failed = False

    for name in sorted(total):
        hit, count = total[name]
        percent = (hit / count * 100) if count else 0.0
        threshold = THRESHOLDS.get(name)

        if threshold is None:
            print(f"{name:28s} {percent:6.2f}%  ({hit}/{count})  无阈值")
            continue

        status = "OK  " if percent >= threshold else "FAIL"
        print(f"{name:28s} {percent:6.2f}%  ({hit}/{count})  阈值 {threshold:.0f}%  {status}")

        if percent < threshold:
            failed = True

    if failed:
        print("\n覆盖率未达标。", file=sys.stderr)
        return 1

    print("\n覆盖率全部达标。")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
