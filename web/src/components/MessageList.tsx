import { useState } from 'react';
import { Alert, Button, Typography } from 'antd';
import { Bubble } from '@ant-design/x';
import { XMarkdown } from '@ant-design/x-markdown';
import type { ChatMessage } from '../types/chat';

const assistantRender = (content: string) => <XMarkdown content={content || ''} />;
const role = {
  assistant: { placement: 'start' as const, contentRender: assistantRender },
  user: { placement: 'end' as const },
};

interface MessageListProps {
  messages: Array<{ id: string | number; message: ChatMessage; status: string }>;
}

export function MessageList({ messages }: MessageListProps) {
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
        footer: message.pendingQuestion ? <Alert type="info" showIcon message={message.pendingQuestion} /> : undefined,
        extra: message.role === 'assistant' && status === 'done' && message.content ? (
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
        ) : undefined,
      }))}
    />
  );
}
