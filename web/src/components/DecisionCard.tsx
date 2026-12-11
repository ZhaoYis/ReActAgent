import { useEffect, useState } from 'react';
import { Alert, Button, Input, Radio, Space, Typography } from 'antd';
import type { PendingInteraction } from '../types/chat';

interface DecisionCardProps {
  interaction: PendingInteraction;
  disabled?: boolean;
  onSubmit: (value: string) => void;
}

export function DecisionCard({ interaction, disabled = false, onSubmit }: DecisionCardProps) {
  const [answer, setAnswer] = useState('');
  const [choice, setChoice] = useState(interaction.options[0]?.value);
  const [submitted, setSubmitted] = useState(false);
  const isDisabled = disabled || submitted;

  const submit = (value: string) => {
    setSubmitted(true);
    onSubmit(value);
  };

  useEffect(() => {
    setAnswer('');
    setChoice(interaction.options[0]?.value);
    setSubmitted(false);
  }, [interaction.id, interaction.options]);

  return (
    <section className="decision-card" aria-label="等待用户决策">
      <div className="decision-heading">
        <span className="decision-icon">?</span>
        <div>
          <Typography.Text strong>
            {interaction.kind === 'Approval' ? '需要你的授权' : interaction.kind === 'Choice' ? '请选择方案' : '需要补充信息'}
          </Typography.Text>
          <Typography.Paragraph className="decision-prompt">{interaction.prompt}</Typography.Paragraph>
        </div>
      </div>

      {interaction.kind === 'Approval' && (
        <div className="approval-details">
          <Typography.Text type="secondary">工具：{interaction.toolName || '未知工具'}</Typography.Text>
          {interaction.argumentsJson && <pre>{interaction.argumentsJson}</pre>}
          <Alert type="warning" showIcon message="批准后，服务端才会执行这次工具调用。" />
        </div>
      )}

      {interaction.kind === 'Choice' && (
        <Radio.Group
          className="decision-options"
          value={choice}
          onChange={(event) => setChoice(event.target.value as string)}
          disabled={isDisabled}
        >
          {interaction.options.map((option) => (
            <Radio.Button key={option.value} value={option.value}>{option.label}</Radio.Button>
          ))}
        </Radio.Group>
      )}

      {interaction.kind === 'Question' && (
        <Input.TextArea
          value={answer}
          onChange={(event) => setAnswer(event.target.value)}
          placeholder="输入你的回答"
          autoSize={{ minRows: 2, maxRows: 5 }}
          maxLength={4000}
          disabled={isDisabled}
        />
      )}

      <Space className="decision-actions">
        {interaction.kind === 'Approval' ? (
          <>
            <Button danger disabled={isDisabled} onClick={() => submit('reject')}>拒绝</Button>
            <Button type="primary" disabled={isDisabled} onClick={() => submit('approve')}>允许执行</Button>
          </>
        ) : (
          <Button
            type="primary"
            disabled={isDisabled || (interaction.kind === 'Question' ? !answer.trim() : !choice)}
            onClick={() => submit(interaction.kind === 'Question' ? answer.trim() : choice!)}
          >
            提交并继续
          </Button>
        )}
      </Space>
    </section>
  );
}
