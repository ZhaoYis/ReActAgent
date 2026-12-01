#!/usr/bin/env bash
# =============================================================================
# ai-review.sh — ReActAgent 本地 AI 代码评审入口
#
# 用途：把"从基准点到 HEAD"的改动交给 AI 评审者（claude code / workbuddy /
#       code-review 技能），按 REVIEW.md 规则评审。执行前先做本仓库的门禁
#       校验（构建零警告 + 单测全绿 + 格式合规），保证评审对象是绿的。
#
# 用法：
#   bash scripts/ai-review.sh                 # 默认基准 HEAD~1（上次提交）
#   bash scripts/ai-review.sh <commit>        # 指定基准 commit
#   bash scripts/ai-review.sh <branch>        # 与分支 merge-base 对比
#   bash scripts/ai-review.sh --no-gate       # 跳过门禁，只出评审材料
#   bash scripts/ai-review.sh --help
#
# 输出：
#   1. 改动清单（文件 + 提交列表）打印到 stdout
#   2. 完整评审上下文写入 .sandbox/ai-review-context.md
#      （评审者可直接读该文件开始评审）
# =============================================================================
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT_DIR="$REPO_ROOT/.sandbox"
CONTEXT_FILE="$OUT_DIR/ai-review-context.md"
RUN_GATE=1
BASE_REF="HEAD~1"

for arg in "$@"; do
  case "$arg" in
    --help|-h)
      sed -n '2,20p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
      exit 0
      ;;
    --no-gate)
      RUN_GATE=0
      ;;
    --*)
      echo "未知参数: $arg (见 --help)" >&2
      exit 2
      ;;
    *)
      BASE_REF="$arg"
      ;;
  esac
done

cd "$REPO_ROOT"

# ---- 0. 校验基准点 ----
if ! git rev-parse --verify "$BASE_REF" >/dev/null 2>&1; then
  echo "✗ 基准点无法解析: $BASE_REF" >&2
  exit 2
fi
BASE_SHA="$(git rev-parse "$BASE_REF")"
HEAD_SHA="$(git rev-parse HEAD)"

if git diff --quiet "$BASE_SHA"...HEAD 2>/dev/null; then
  echo "✗ 基准点与 HEAD 之间无改动（空 diff），没有可评审内容" >&2
  exit 2
fi

echo "🔍 评审范围: $BASE_SHA ($BASE_REF) → $HEAD_SHA (HEAD)"
echo ""

# ---- 1. 门禁校验（默认开启，--no-gate 跳过）----
if [[ "$RUN_GATE" -eq 1 ]]; then
  echo "⏳ 运行门禁校验（构建零警告 + 单测 + 格式）..."
  echo ""

  if ! dotnet build --nologo -v q >/dev/null 2>&1; then
    echo "✗ 门禁失败: dotnet build 未通过（必须零警告）" >&2
    exit 1
  fi
  echo "  ✓ dotnet build 通过"

  if ! dotnet test tests/ReActAgent.Tests --nologo -v q >/dev/null 2>&1; then
    echo "✗ 门禁失败: 单元测试未通过" >&2
    exit 1
  fi
  echo "  ✓ 单元测试通过"

  if ! dotnet format --verify-no-changes >/dev/null 2>&1; then
    echo "✗ 门禁失败: dotnet format 未合规" >&2
    exit 1
  fi
  echo "  ✓ dotnet format 合规"
  echo ""
fi

# ---- 2. 收集评审材料 ----
COMMITS="$(git log "$BASE_SHA"..HEAD --oneline)"
CHANGED_FILES="$(git diff --name-only "$BASE_SHA"...HEAD)"
STAT="$(git diff --stat "$BASE_SHA"...HEAD)"

mkdir -p "$OUT_DIR"

cat > "$CONTEXT_FILE" <<EOF
# AI 评审上下文 — ReActAgent

> 由 scripts/ai-review.sh 生成，${CURRENT_TIME:-$(date '+%Y-%m-%d %H:%M')}

## 评审对象

- 基准点: $BASE_SHA ($BASE_REF)
- HEAD:   $HEAD_SHA
- 评审命令: git diff $BASE_SHA...HEAD

## 提交列表

$COMMITS

## 改动文件

$CHANGED_FILES

## 统计

$STAT

## 评审依据（必读）

1. REVIEW.md — 评审规则（失败红线 / 必审区域 / 分档输出）
2. AGENTS.md — 编码规范（分层 / 禁止项 / 注释检查项 5.13 / 正反例 5.14）
3. docs/DEVELOPMENT_PLAN-STATUS.md 第 3 节 — 历史上修复的真实缺陷（评审时应检查同类问题是否复发）

## 评审指令

按 REVIEW.md 执行双轴评审：

- **Standards 轴**：改动是否符合 AGENTS.md 规范与 REVIEW.md 红线？
- **Spec 轴**：改动是否实现了它声称要做的事（对照提交信息 / 关联 issue / 计划文档）？

输出要求：
1. 每条 finding 必须带 文件:行号 引用
2. 分档: Important / Nit / Pre-existing
3. 顶部汇总: 问题总数 + 分档计数
EOF

echo "📄 评审上下文已写入: $CONTEXT_FILE"
echo ""
echo "改动文件 ($(echo "$CHANGED_FILES" | wc -l | tr -d ' ') 个):"
echo "$CHANGED_FILES" | sed 's/^/  /'
echo ""
echo "提交 ($(echo "$COMMITS" | wc -l | tr -d ' ') 条):"
echo "$COMMITS" | sed 's/^/  /'
echo ""
echo "✅ 评审材料就绪。请用 AI 评审者（code-review 技能 / claude code / workbuddy）"
echo "   读取 $CONTEXT_FILE 并执行评审。"
