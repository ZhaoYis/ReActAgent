# ReAct Agent Web

基于 React、TypeScript 与 Ant Design X 的流式聊天前端。

## 启动

```bash
pnpm install
pnpm run dev
```

在浏览器打开 `http://localhost:5173`。Vite 将 `/chat/*` 代理到 `http://localhost:5000`，因此开发时无需额外配置 CORS。请先启动仓库中的 Hosting 服务。

生产构建：

```bash
pnpm run build
pnpm run preview
```

## 接口适配

`src/utils/ReActChatProvider.ts` 使用 `XRequest` 与 `AbstractChatProvider` 对接 `POST /chat/stream`。请求体为 `{ input, sessionId? }`。后端 SSE 事件映射如下：

- `delta`：`{ "text": "增量文本" }`，逐段追加到 assistant 消息。
- `event`：轨迹事件；若包含 `{ "error": "..." }`，显示错误提示。
- `done`：包含 `content`、`sessionId`、`state` 和可选 `pendingQuestion` 的最终响应。

如需连接其他地址，可用 `VITE_CHAT_URL` 指定完整 URL。浏览器直接跨域请求时，后端需允许前端源的 CORS；本地开发默认使用 Vite 代理。
