import { App, Button, Card, Form, Input, InputNumber, Select, Spin, Switch, Tag, Typography } from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { ApiError } from '../../../api/errors'
import { DataState } from '../../../shared/ui/DataState'
import scroll from '../../chats/components/ChatScrollbar.module.css'
import { adminSettingsApi, type AdminSettings } from '../api/adminSettingsApi'
import {
  cavemanModes, compressionModes, day, fileFields, fileSizeError, gigabyte, megabyte, positiveInteger,
  retentionError, retentionFields, retentionHint, settingsPatch, toForm, validThresholds, type SettingsForm,
} from '../model/settingsForm'
import styles from './AdminSettingsPage.module.css'

const queryKey = (user: string) => ['adminSettings', user]

function forbidden(error: unknown) {
  return error instanceof ApiError && error.status === 403
}

function options(labels: Record<string, string>) {
  return Object.entries(labels).map(([value, label]) => ({ value, label }))
}

function ScaledField({ name, label, unit, scale, original }: {
  name: [string, string], label: string, unit: string, scale: number, original: number,
}) {
  const value = Form.useWatch(name)
  const hint = scale === day ? retentionHint(value, original) : undefined
  return <Form.Item name={name} label={label} extra={hint} rules={[{
    validator: (_, value) => {
      const error = scale === day ? retentionError(value, original) : fileSizeError(value, scale, original)
      return error ? Promise.reject(new Error(error)) : Promise.resolve()
    },
  }]}>
    <Input suffix={unit} inputMode="decimal" />
  </Form.Item>
}

function QuotaThresholds({ id, value = [], onChange, disabled }: {
  id?: string, value?: number[], onChange?: (values: number[]) => void, disabled: boolean,
}) {
  const [next, setNext] = useState<number | null>(null)
  const [error, setError] = useState('')

  function add() {
    if (disabled || next === null) return
    if (!positiveInteger(next) || next > 100) {
      setError('Введите целое число от 1 до 100')
      return
    }
    if (value.includes(next)) {
      setError('Этот порог уже добавлен')
      return
    }
    onChange?.([...value, next])
    setNext(null)
    setError('')
  }

  return <div className={styles.thresholds}>
    <div className={styles.thresholdEntry}>
      <InputNumber id={id} value={next} suffix="%" controls={false} inputMode="numeric" disabled={disabled}
        status={error ? 'error' : undefined} aria-describedby={error ? `${id}-error` : undefined}
        onChange={number => { setNext(number); setError('') }}
        onPressEnter={event => { event.preventDefault(); add() }} />
      <Button icon={<PlusOutlined />} disabled={disabled || next === null} onClick={add}>Добавить</Button>
    </div>
    {error && <Typography.Text type="danger" id={`${id}-error`} role="alert">{error}</Typography.Text>}
    {value.length > 0 ? <div className={styles.tags}>
      {value.map(percent => <Tag key={percent}
        closable={disabled ? false : { 'aria-label': `Удалить порог ${percent}%` }}
        onClose={event => {
          event.preventDefault()
          if (disabled) return
          onChange?.(value.filter(item => item !== percent))
          setError('')
        }}>{percent}%</Tag>)}
    </div> : <Typography.Text type="secondary">Пороги не заданы</Typography.Text>}
  </div>
}

function SettingsEditor({ current, user }: { current: AdminSettings, user: string }) {
  const [form] = Form.useForm<SettingsForm>()
  const [original, setOriginal] = useState(current)
  const [edited, setEdited] = useState(false)
  const saving = useRef(false)
  const client = useQueryClient()
  const { message } = App.useApp()
  const save = useMutation({ mutationFn: adminSettingsApi.update, retry: false })

  function restore(settings: AdminSettings) {
    setOriginal(settings)
    form.resetFields()
    form.setFieldsValue(toForm(settings))
    setEdited(false)
  }

  function submit(values: SettingsForm) {
    if (saving.current) return
    const body = settingsPatch(original, values)
    if (!body) return
    if (!Object.keys(body).length) {
      restore(current)
      save.reset()
      return
    }
    saving.current = true
    save.mutate(body, {
      onSuccess: settings => {
        client.setQueryData(queryKey(user), settings)
        if (body.file_limits) void client.invalidateQueries({ queryKey: ['clientSettings'] })
        restore(settings)
        void message.success('Настройки сохранены', 3)
      },
      onSettled: () => { saving.current = false },
    })
  }

  return <Form form={form} name="admin-settings" layout="vertical" requiredMark={false} initialValues={toForm(current)}
    disabled={save.isPending} onFinish={submit} onValuesChange={() => { setEdited(true); save.reset() }}
    className={styles.form}>
    <Card title="Системный промпт" size="small" className={`${styles.card} ${styles.wide}`}>
      <Form.Item<SettingsForm> name="system_prompt" label="Текст промпта"
        extra="Используется в последующих запросах.">
        {/* Fractional rows reduce the outer height by 25% with padding and borders preserved. */}
        <Input.TextArea classNames={{ textarea: scroll.scrollbar }} autoSize={{ minRows: 1.3864, maxRows: 6.6364 }} />
      </Form.Item>
    </Card>
    <Card title="Сжатие контекста и краткость" size="small" className={styles.card}>
      <div className={styles.compressionGroups}>
        <section className={styles.settingGroup}>
          <div className={styles.groupHeading}>
            <h3>LLMLingua-2</h3>
            <Form.Item<SettingsForm> name={['compression', 'enabled']} valuePropName="checked">
              <Switch aria-label="Сжатие LLMLingua-2" />
            </Form.Item>
          </div>
          <Typography.Text type="secondary">Сжимает входной контекст перед отправкой в модель.</Typography.Text>
          <Form.Item<SettingsForm> name={['compression', 'mode']} label="Режим сжатия">
            <Select options={options(compressionModes)} />
          </Form.Item>
        </section>
        <section className={styles.settingGroup}>
          <h3>Caveman</h3>
          <Typography.Text type="secondary">Добавляет модели инструкцию отвечать короче.</Typography.Text>
          <Form.Item<SettingsForm> name="caveman_mode" label="Степень краткости">
            <Select options={options(cavemanModes)} />
          </Form.Item>
        </section>
      </div>
    </Card>
    <Card title="Ограничения файлов" size="small" className={styles.card}>
      <div className={styles.fields}>
        <ScaledField name={['file_limits', 'max_file_bytes']} label={fileFields.max_file_bytes}
          unit="МБ" scale={megabyte} original={original.file_limits.max_file_bytes} />
        <ScaledField name={['file_limits', 'max_user_bytes']} label={fileFields.max_user_bytes}
          unit="ГБ" scale={gigabyte} original={original.file_limits.max_user_bytes} />
        <Form.Item name={['file_limits', 'max_attachments']} label={fileFields.max_attachments} rules={[
          { required: true, message: 'Укажите количество вложений' },
          {
            validator: (_, value: number | null | undefined) => {
              if (value == null || positiveInteger(value)) return Promise.resolve()
              return Promise.reject(new Error(Number(value) <= 0
                ? 'Количество должно быть больше нуля' : 'Введите целое число'))
            },
          },
        ]}>
          <InputNumber controls={false} inputMode="numeric" />
        </Form.Item>
      </div>
    </Card>
    <Card title="Сроки хранения" size="small" className={styles.card}>
      <div className={styles.fields}>
        {(Object.keys(retentionFields) as (keyof AdminSettings['retention'])[]).map(name =>
          <ScaledField key={name} name={['retention', name]} label={retentionFields[name]}
            unit="дн." scale={day} original={original.retention[name]} />)}
      </div>
    </Card>
    <Card title="Предупреждения о квотах" size="small" className={styles.card}>
      <Form.Item<SettingsForm> name="quota_warning_percentages" label="Пороги оставшегося лимита"
        extra="Уведомления отправляются пользователю при достижении указанных порогов остатка лимита"
        rules={[{ validator: (_, value) => validThresholds(value)
          ? Promise.resolve() : Promise.reject(new Error('Укажите уникальные целые проценты от 1 до 100')) }]}>
        <QuotaThresholds disabled={save.isPending} />
      </Form.Item>
    </Card>
    {save.isError && <div className={styles.wide}>
      <DataState inline kind={forbidden(save.error) ? 'denied' : 'error'} title="Не удалось сохранить настройки"
        description={forbidden(save.error) ? 'У вас нет доступа к изменению настроек.' :
          save.error instanceof ApiError && save.error.status === 422
            ? 'Сервер отклонил значения. Проверьте настройки и попробуйте снова.'
            : undefined} />
    </div>}
    <div className={styles.actions}>
      <Button disabled={!edited} onClick={() => { restore(current); save.reset() }}>Отмена</Button>
      <Button type="primary" htmlType="submit" disabled={!edited} loading={save.isPending}>Сохранить</Button>
    </div>
  </Form>
}

export function AdminSettingsPage({ user }: { user: string }) {
  const query = useQuery({
    queryKey: queryKey(user), queryFn: ({ signal }) => adminSettingsApi.get(signal),
    refetchOnMount: 'always', gcTime: 0,
  })
  const unavailable = forbidden(query.error)

  return <div className={styles.page}>
    {query.isError ? <DataState kind={unavailable ? 'denied' : 'error'}
      title={unavailable ? undefined : 'Не удалось загрузить настройки'}
      description={unavailable ? 'У вас нет доступа к системным настройкам.' : undefined}
      busy={query.isFetching} retryDenied retry={() => void query.refetch()} /> :
      !query.data || !query.isFetchedAfterMount
        ? <div className={styles.loading} role="status"><Spin /> Загрузка настроек</div>
        : <SettingsEditor key={user} current={query.data} user={user} />}
  </div>
}
