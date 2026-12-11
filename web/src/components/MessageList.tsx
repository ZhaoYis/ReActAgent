import { useState } from 'react';
import { Alert, Button, Tag, Typography } from 'antd';
import { Bubble } from '@ant-design/x';
import { XMarkdown } from '@ant-design/x-markdown';
import type { ChatMessage, PendingInteraction } from '../types/chat';
import { DecisionCard } from './DecisionCard';

const assistantRender = (content: string) => <XMarkdown content={content || ''} />;
const role = {
  assistant: { placement: 'start' as const, contentRender: assistantRender },
  user: { placement: 'end' as const },
};

interface MessageListProps {
  messages: Array<{ id: string | number; message: ChatMessage; status: string }>;
  isRequesting: boolean;
  onDecision: (interaction: PendingInteraction, value: string) => void;
}

function displayValue(value: unknown): string {
  if (typeof value === 'string') return value;
  try {
    return JSON.stringify(value, null, 2) ?? '';
  } catch {
    return String(value);
  }
}

const toolStatus: Record<string, { label: string; color: string }> = {
  running: { label: '执行中', color: 'processing' },
  success: { label: '已完成', color: 'success' },
  error: { label: '失败', color: 'error' },
};

export function MessageList({ messages, isRequesting, onDecision }: MessageListProps) {
  const [copied, setCopied] = useState(false);

  if (messages.length === 0) {
    return (
      <div className="empty-state">
        <div className="empty-mark">✳</div>
        <Typography.Title level={2}>有什么可以一起解决？</Typography.Title>
        <Typography.Paragraph>描述你的问题，ReAct Agent 会逐步分析并给出答案。</Typography.Paragraph>
      </div>
    );
  }

  return (
    <Bubble.List
      className="message-list"
      role={role}
      items={messages.map(({ id, message, status }) => ({
        key: id,
        role: message.role,
        content: message.content,
        loading: status === 'loading' && !message.content,
        typing: status === 'updating' && message.role === 'assistant',
        footer: (
          <div className="message-meta">
            {message.pendingQuestion && !message.pendingInteraction && <Alert type="info" showIcon message={message.pendingQuestion} />}
            {message.pendingInteraction && (
              <DecisionCard
                interaction={message.pendingInteraction}
                disabled={isRequesting}
                onSubmit={(value) => onDecision(message.pendingInteraction!, value)}
              />
            )}
            {message.tools && message.tools.length > 0 && (
              <div className="tool-list">
                {message.tools.map((tool) => {
                  const badge = toolStatus[tool.status];
                  return (
                    <details className="tool-card" key={`${tool.agentName || 'main'}:${tool.id}`}>
                      <summary>
                        <span className="tool-name">{tool.name}</span>
                        <Tag color={badge.color}>{badge.label}</Tag>
                        {tool.agentName && <Typography.Text type="secondary">{tool.agentName}</Typography.Text>}
                      </summary>
                      <div className="tool-detail">
                        <Typography.Text type="secondary">参数</Typography.Text>
                        <pre>{tool.code}</pre>
                        {tool.error && <Alert type="error" showIcon message={tool.error} />}
                        {tool.output !== undefined && (
                          <>
                            <Typography.Text type="secondary">输出</Typography.Text>
                            <pre>{displayValue(tool.output)}</pre>
                          </>
                        )}
                      </div>
                    </details>
                  );
                })}
              </div>
            )}
            <div className="message-time-row">
              {message.status === 'error' && <Tag color="error">回复异常</Tag>}
              <Typography.Text className="message-time" type="secondary">
                {new Intl.DateTimeFormat('zh-CN', { hour: '2-digit', minute: '2-digit' }).format(new Date(message.time))}
              </Typography.Text>
              {message.role === 'assistant' && status === 'done' && message.content && (
                <Button
                  type="text"
                  size="small"
                  onClick={async () => {
                    await navigator.clipboard.writeText(message.content);
                    setCopied(true);
                    window.setTimeout(() => setCopied(false), 1400);
                  }}
                >
                  {copied ? '已复制' : '复制'}
                </Button>
              )}
            </div>
          </div>
        ),
      }))}
    />
  );
}
