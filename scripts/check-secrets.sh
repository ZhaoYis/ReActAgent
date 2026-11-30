#!/usr/bin/env bash
#
# 扫描仓库中疑似泄露的密钥，用于提交前自检。
#
# 扫描范围：
#   1. Git 已跟踪的文件；
#   2. 未跟踪且未被 .gitignore 排除的文件（即将入库的新文件）；
#   3. 暂存区的待提交内容。
#
# 被 .gitignore 排除的文件（如 appsettings.Development.json）不在扫描范围内，
# 因为它们不会进入仓库。

set -uo pipefail

PATTERN='sk-[A-Za-z0-9_-]{20,}|sk_live_[A-Za-z0-9]{20,}|ghp_[A-Za-z0-9]{30,}|gho_[A-Za-z0-9]{30,}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{30,}'

hits=0

echo "==> 扫描已跟踪文件"
if git grep -nEI "$PATTERN" -- . ; then
    hits=1
fi

echo "==> 扫描未跟踪文件（不含被忽略的本地私有配置）"
untracked="$(git ls-files --others --exclude-standard)"
if [ -n "$untracked" ]; then
    # shellcheck disable=SC2086
    if grep -nEI "$PATTERN" $untracked 2>/dev/null ; then
        hits=1
    fi
fi

echo "==> 扫描暂存区内容"
if git diff --cached -U0 | grep -nEI "$PATTERN" ; then
    hits=1
fi

if [ "$hits" -ne 0 ]; then
    echo
    echo "检测到疑似密钥。请改用环境变量（OPENAI_API_KEY 等）或把密钥写入不入库的本地配置文件。"
    exit 1
fi

echo "未检测到疑似密钥。"
