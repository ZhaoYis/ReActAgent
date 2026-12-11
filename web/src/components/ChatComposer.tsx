import { useState } from 'react';
import { Button, Input, Tooltip } from 'antd';
import { ArrowUpOutlined, StopOutlined } from '@ant-design/icons';

interface ChatComposerProps {
  loading: boolean;
  onSubmit: (value: string) => void;
  onCancel: () => void;
}

export function ChatComposer({ loading, onSubmit, onCancel }: ChatComposerProps) {
  const [value, setValue] = useState('');
  const submit = () => {
    const input = value.trim();
    if (!input || loading) return;
    onSubmit(input);
    setValue('');
  };

  return (
    <div className="composer-shell">
      <Input.TextArea
        value={value}
        onChange={(event) => setValue(event.target.value)}
        onPressEnter={(event) => {
          if (!event.shiftKey) {
            event.preventDefault();
            submit();
          }
        }}
        placeholder="发送消息，Enter 发送，Shift + Enter 换行"
        autoSize={{ minRows: 1, maxRows: 6 }}
        maxLength={8000}
        aria-label="输入消息"
        disabled={loading}
      />
      {loading ? (
        <Tooltip title="停止生成">
          <Button className="send-button stop-button" type="primary" icon={<StopOutlined />} onClick={onCancel} aria-label="停止生成" />
        </Tooltip>
      ) : (
        <Tooltip title="发送消息">
          <Button className="send-button" type="primary" icon={<ArrowUpOutlined />} onClick={submit} disabled={!value.trim()} aria-label="发送消息" />
        </Tooltip>
      )}
      <div className="composer-hint">AI 生成的内容可能不准确，请核实重要信息。</div>
    </div>
  );
}
