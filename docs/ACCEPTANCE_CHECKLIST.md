# 验收清单

> 对应 `docs/DEVELOPMENT_PLAN.md` 第 15 章的验收标准（Definition of Done）。
> 每条给出可复制的命令与期望结果，逐条勾选即可完成验收。
>
> **前置条件**（缺任一项则对应条目无法验证）：
>
> | 环境变量 | 用途 | 示例 |
> |---|---|---|
> | `OPENAI_API_KEY` | 模型服务鉴权 | `sk-xxxx` |
> | `OPENAI_BASE_URL` | 服务基础地址（含 `/v1`） | `https://api.openai.com/v1` |
> | `OPENAI_MODEL` | 模型名 | `gpt-4o-mini` |
> | `MCP_TEST_COMMAND` | 真实 MCP 服务器可执行文件（仅第 6 条需要） | `npx` |
> | `MCP_TEST_ARGS` | MCP 服务器启动参数（可选） | `-y @modelcontextprotocol/server-everything` |

---

## 1. 构建零警告

```bash
dotnet build
```

期望：`0 个警告`、`0 个错误`。`TreatWarningsAsErrors` 与 `GenerateDocumentationFile` 已生效，
缺失 XML 文档会直接编译失败。

- [ ] 通过

## 2. 测试全绿，集成测试缺密钥时跳过而非失败

```bash
dotnet test
```

期望：单元测试全部通过；未设置 `OPENAI_*` 时集成测试快速跳过且不失败。

```bash
# 有密钥时，集成测试真正执行
OPENAI_API_KEY=... OPENAI_BASE_URL=... OPENAI_MODEL=... \
  dotnet test --filter "Category=Integration"
```

- [ ] 通过

## 3. CLI 跑通三个真实场景

### 3.1 需要计算 + 多轮工具调用后给出最终答案

```bash
dotnet run --project src/ReActAgent.Cli -- --input "请计算 (123 + 456) * 7"
```

期望：输出中出现 `calculator` 行动记录，最终答案为 `4053`。

### 3.2 读写沙箱文件，且越权路径被拒

```bash
dotnet run --project src/ReActAgent.Cli -- --input "把 hello 写入 sandbox/hello.txt"
cat .sandbox/hello.txt
```

期望：文件内容为 `hello`；请求写入 `../escape.txt` 时被拒绝并提示超出沙箱范围。

### 3.3 纯对话不触发工具

```bash
dotnet run --project src/ReActAgent.Cli -- --input "用一句话解释什么是幂等性"
```

期望：输出中没有 `行动` 记录。

- [ ] 3.1 通过　- [ ] 3.2 通过　- [ ] 3.3 通过

## 4. 流式输出稳定，工具参数聚合正确

```bash
dotnet run --project src/ReActAgent.Cli -- --input "讲个笑话"
```

期望：内容逐字实时出现，无重复、无丢字；关闭流式后输出内容一致：

```bash
dotnet run --project src/ReActAgent.Cli -- --no-stream --input "讲个笑话"
```

工具参数聚合由单元测试保证：

```bash
dotnet test --filter "FullyQualifiedName~ToolCallAccumulatorTests"
```

- [ ] 通过

## 5. 会话记忆生效

```bash
printf '/session demo\n我叫小明，请记住我的名字\n我叫什么名字？\n/exit\n' \
  | dotnet run --project src/ReActAgent.Cli
```

期望：第二个问题回答"你叫小明"。注意会话存储是**进程内存**实现，
退出进程即丢失，跨进程续接需要替换 `ISessionStore` 实现。

- [ ] 通过

## 6. 真实 MCP 服务器的工具可被发现并调用

```bash
export MCP_TEST_COMMAND=npx
export MCP_TEST_ARGS="-y @modelcontextprotocol/server-everything"
dotnet test --filter "Category=Integration&FullyQualifiedName~McpLiveTests"
```

期望：测试通过，说明 `initialize → tools/list` 流程正常，工具名形如 `mcp__live__xxx`。

CLI 侧验证（需在 `appsettings.Development.json` 中配置 `Mcp:Enabled` 与服务器列表）：

```bash
dotnet run --project src/ReActAgent.Cli -- --list-tools
```

期望：工具清单中包含 `mcp__<服务器名>__<工具名>`。

- [ ] 通过

## 7. 文档齐备

| 文档 | 检查点 |
|---|---|
| `README.md` | 快速开始、支持的服务商配置 |
| `docs/ARCHITECTURE.md` | 分层与扩展点 |
| `docs/USAGE.md` | 配置项、CLI 用法、工具清单、智能体灵魂 |
| `docs/DEVELOPMENT_PLAN-STATUS.md` | 执行进度与已知限制 |
| `docs/AGENT_SOUL_DESIGN.md` | 灵魂的设计方案（注入位置、覆盖语义、文件格式） |

- [ ] 通过

## 8. 服务宿主与 Swagger 文档

```bash
OPENAI_API_KEY=... OPENAI_MODEL=... \
  dotnet run --project src/ReActAgent.Hosting
```

期望：

- `GET /health` 返回 200 与 `{"status":"ok"}`。
- `GET /swagger/v1/swagger.json` 返回 200，文档中包含 `/chat`、`/chat/stream`、`/health`。
- `GET /swagger` 返回 Swagger UI 页面。

```bash
# 非 Development 环境不挂载文档：文档地址返回 404
ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS=http://localhost:5001 \
  dotnet run --project src/ReActAgent.Hosting --no-launch-profile &
curl -s -o /dev/null -w "%{http_code}" http://localhost:5001/swagger/v1/swagger.json
```

期望：`404`。

- [ ] 通过

## 9. 智能体灵魂生效

```bash
# 默认：系统提示词含内置人设（名字「小艺」）
dotnet run --project src/ReActAgent.Cli -- --input "你是谁"

# 关闭：系统提示词不含身份信息
Soul__Enabled=false dotnet run --project src/ReActAgent.Cli -- --input "你是谁"

# 走灵魂文件
Soul__Path=./soul/SOUL.md dotnet run --project src/ReActAgent.Cli -- --input "你是谁"
```

期望：默认与走文件两种情况下回答都体现人设；关闭后回答不再自称「小艺」。
（默认配置已指向随应用分发的 `./soul/SOUL.md`，从仓库根或其它目录启动都能命中。）

- [ ] 通过

## 10. 仓库中无任何密钥

```bash
bash scripts/check-secrets.sh
git grep -nE "sk-[A-Za-z0-9_-]{20,}" -- .   # 应无输出
```

期望：脚本输出"未检测到疑似密钥"；密钥只出现在环境变量或不入库的本地配置中。

- [ ] 通过

## 11. 离线评测骨架可用

```bash
dotnet run --project tests/ReActAgent.Eval -- selfcheck
```

期望：输出 "MiniEval 离线自检" 报告，样例数据集全部 PASS，进程退出码为 0。

```bash
# 用真实模型跑自己的数据集（需要 OPENAI_API_KEY 与 OPENAI_MODEL）
OPENAI_API_KEY=... OPENAI_MODEL=... \
  dotnet run --project tests/ReActAgent.Eval -- run --dataset datasets/sample.jsonl
```

- [ ] 通过

---

## 附：提交前自检

```bash
dotnet build                            # 零警告
dotnet test                             # 全绿
dotnet format --verify-no-changes       # 格式合规
bash scripts/check-coverage.sh          # 覆盖率达标
bash scripts/check-secrets.sh           # 无密钥
dotnet run --project tests/ReActAgent.Eval -- selfcheck   # 评测骨架可用
```
