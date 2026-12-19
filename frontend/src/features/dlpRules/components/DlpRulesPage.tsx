import { DeleteOutlined, EditOutlined, EyeOutlined, PlusOutlined, SafetyOutlined, UserOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { App, Button, Form, Input, Modal, Select, Spin, Switch, Table, Tag, Tooltip } from 'antd'
import type { TableColumnsType } from 'antd'
import { useRef, useState, type ReactNode } from 'react'
import { ApiError } from '../../../api/errors'
import { DataState } from '../../../shared/ui/DataState'
import workspace from '../../../app/components/WorkspacePage.module.css'
import scroll from '../../chats/components/ChatScrollbar.module.css'
import { FilePager } from '../../files/components/FilePager'
import { LibrarySearch } from '../../files/components/LibraryFilters'
import { dlpRulesApi, type Rule } from '../api/dlpRulesApi'
import {
  createDefinition, dataTypeError, dataTypeOptions, editDefinition, editableRule,
  requiredRuleTextError, requiredRuleTextErrors, ruleDetails, ruleIdError, type RuleFields,
} from '../model/ruleDefinition'
import { ruleMatches, ruleName, ruleType } from '../model/ruleList'
import styles from './DlpRulesPage.module.css'

type Dialog = { kind: 'create' } | { kind: 'edit', rule: Rule, fields: RuleFields } |
  { kind: 'delete', rule: Rule } | { kind: 'details', rule: Rule }
type Command = { kind: 'create', fields: RuleFields } |
  { kind: 'update', id: string, definition: Rule['definition'] } |
  { kind: 'toggle', id: string, enabled: boolean } | { kind: 'delete', id: string }

async function mutateRule(command: Command): Promise<Rule | void> {
  if (command.kind === 'create') return dlpRulesApi.create({ definition: createDefinition(command.fields) })
  if (command.kind === 'delete') return dlpRulesApi.remove(command.id)
  return dlpRulesApi.update(command.id,
    command.kind === 'toggle' ? { enabled: command.enabled } : { definition: command.definition })
}

function mutationError(error: unknown) {
  if (error instanceof ApiError) {
    if (error.status === 403) return 'Это действие недоступно для текущей сессии или правила.'
    if (error.status === 404) return 'Правило больше недоступно. Обновите список.'
    if (error.status === 409) return 'Правило с таким идентификатором уже существует или его состояние изменилось. Обновите список.'
    if (error.status === 400 || error.status === 422) return 'Сервис отклонил правило. Проверьте поля и синтаксис RE2.'
    if (error.status === 504 || error.kind === 'timeout' || error.kind === 'network')
      return 'Сервис не подтвердил результат. Обновите список перед повтором.'
  }
  return 'Сервис правил DLP недоступен. Попробуйте позже.'
}

function denied(error: unknown) {
  return error instanceof ApiError && (error.status === 401 || error.status === 403)
}

function requiredTextRule(field: Parameters<typeof requiredRuleTextError>[0]) {
  return {
    required: true,
    validator: async (_: unknown, value: unknown) => {
      const message = requiredRuleTextError(field, value)
      if (message) throw new Error(message)
    },
  }
}

function RuleEditor({ fields, busy, error, close, submit }: {
  fields?: RuleFields, busy: boolean, error: unknown, close: () => void, submit: (values: RuleFields) => void,
}) {
  const [form] = Form.useForm<RuleFields>()

  function finish(values: RuleFields) {
    const errors: { name: keyof RuleFields, errors: string[] }[] = requiredRuleTextErrors(values)
    const idError = ruleIdError(values.id)
    if (idError) errors.push({ name: 'id', errors: [idError] })
    const categoryError = dataTypeError(values.dataType)
    if (categoryError) errors.push({ name: 'dataType', errors: [categoryError] })
    if (errors.length) {
      form.setFields(errors)
      return
    }
    submit(values)
  }

  return <Modal open centered title={fields ? 'Редактировать правило' : 'Создать правило'}
    footer={null} onCancel={close} closable={!busy} mask={{ closable: !busy }}
    classNames={{ wrapper: scroll.scrollbar }}>
    <Form<RuleFields> form={form} name="dlp-rule" layout="vertical" requiredMark disabled={busy}
      initialValues={fields ?? { id: '', name: '', regex: '', placeholder: '', banlist: [] }}
      onFinish={finish}
      className={styles.editor}>
      <fieldset className={styles.fieldGroup}>
        <legend>Общая информация</legend>
        <Form.Item name="name" label="Название" rules={[requiredTextRule('name')]}>
          <Input placeholder="Например, номер заявки" />
        </Form.Item>
        <Form.Item name="id" label="Идентификатор"
          extra="Не изменяется после создания"
          rules={[{ required: true, validator: async (_, value: unknown) => {
            const message = ruleIdError(value)
            if (message) throw new Error(message)
          } }]}>
          <Input placeholder="request-number" readOnly={!!fields} />
        </Form.Item>
        <Form.Item name="dataType" label="Категория данных"
          rules={[{ required: true, validator: async (_, value: unknown) => {
            const message = dataTypeError(value)
            if (message) throw new Error(message)
          } }]}>
          <Select options={[...dataTypeOptions]} />
        </Form.Item>
      </fieldset>
      <fieldset className={styles.fieldGroup}>
        <legend>Обнаружение данных</legend>
        <Form.Item name="regex" label="Регулярное выражение (RE2)"
          extra="Шаблон поиска чувствительных данных" rules={[requiredTextRule('regex')]}>
          <Input.TextArea placeholder="REQ-[0-9]{6}" classNames={{ textarea: scroll.scrollbar }}
            autoSize={{ minRows: 2, maxRows: 6 }} />
        </Form.Item>
        <Form.Item name="banlist" label="Исключения"
          extra="Значения, которые не нужно маскировать по данному правилу">
          <Select mode="tags" open={false} suffix={null} placeholder="Введите значение и нажмите Enter" />
        </Form.Item>
      </fieldset>
      <fieldset className={styles.fieldGroup}>
        <legend>Маскирование данных</legend>
        <Form.Item name="placeholder" label="Метка маскирования" extra="REQUEST_NUMBER → &lt;REQUEST_NUMBER_1&gt;"
          rules={[requiredTextRule('placeholder')]}>
          <Input placeholder="REQUEST_NUMBER" />
        </Form.Item>
      </fieldset>
      {error != null && <DataState inline kind={denied(error) ? 'denied' : 'error'} title="Не удалось сохранить правило"
        description={mutationError(error)} />}
      <div className={styles.footer}>
        <Button onClick={close}>Отмена</Button>
        <Button htmlType="submit" type="primary" loading={busy}>{fields ? 'Сохранить' : 'Создать'}</Button>
      </div>
    </Form>
  </Modal>
}

function RuleAction({ icon, label, name, disabled, onClick }: {
  icon: ReactNode, label: string, name: string, disabled: boolean, onClick: () => void,
}) {
  return <Tooltip title={label}>
    <Button type="text" size="small" icon={icon} disabled={disabled}
      aria-label={`${label}: ${name}`} onClick={onClick} />
  </Tooltip>
}

function RuleDetails({ rule, activity, error, close }: {
  rule: Rule, activity: ReactNode, error: unknown, close: () => void,
}) {
  const { category, regex, banlist, placeholder } = ruleDetails(rule.definition)
  return <Modal open centered title="Сведения о правиле" onCancel={close} classNames={{ wrapper: scroll.scrollbar }}
    footer={<Button onClick={close}>Закрыть</Button>}>
    <div className={styles.details}>
      <dl className={`${styles.metadata} ${styles.detailsStatus}`}>
        <dt>Тип правила</dt><dd><Tag>{ruleType(rule)}</Tag></dd>
        <dt>Активно</dt><dd>{activity}</dd>
      </dl>
      {error != null && <DataState inline kind={denied(error) ? 'denied' : 'error'} title="Не удалось обновить активность"
        description={mutationError(error)} />}
      <section>
        <h3>Общая информация</h3>
        <dl className={styles.metadata}>
          <dt>Название</dt><dd>{ruleName(rule)}</dd>
          <dt>Идентификатор</dt><dd><code>{rule.rule_id}</code></dd>
          <dt>Категория данных</dt><dd>{category ?? 'Категория не указана или неизвестна'}</dd>
        </dl>
      </section>
      <section>
        <h3>Обнаружение данных</h3>
        <dl className={styles.metadata}>
          <div className={styles.patternField}>
            <dt>Регулярное выражение (RE2)</dt>
            <dd>{regex ? <code className={styles.pattern}>{regex}</code> : 'Выражение не задано'}</dd>
          </div>
          <dt>Исключения</dt>
          <dd>{banlist.length ? <div className={styles.exceptionTags}>
            {banlist.map((entry, index) => <Tag key={`${index}:${entry}`}>{entry}</Tag>)}
          </div> : 'Исключений нет'}</dd>
        </dl>
      </section>
      <section>
        <h3>Маскирование данных</h3>
        <dl className={styles.metadata}>
          <dt>Метка маскирования</dt><dd>{placeholder ?? 'Метка не задана'}</dd>
        </dl>
      </section>
    </div>
  </Modal>
}

export function DlpRulesPage({ user }: { user: string }) {
  const [dialog, setDialog] = useState<Dialog>()
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [toggling, setToggling] = useState<string>()
  const locked = useRef(false)
  const client = useQueryClient()
  const { message } = App.useApp()
  const queryKey = ['dlpRules', user]
  const query = useQuery({
    queryKey, queryFn: ({ signal }) => dlpRulesApi.list(signal), retry: false,
  })
  const mutation = useMutation({
    mutationFn: mutateRule, retry: false,
    onSuccess: async (updated, command) => {
      if (command.kind === 'toggle' && updated) {
        client.setQueryData<typeof query.data>(queryKey, list => list && {
          ...list, items: list.items.map(rule => rule.rule_id === updated.rule_id ? updated : rule),
        })
      }
      await client.invalidateQueries({ queryKey })
      if (command.kind !== 'toggle') setDialog(undefined)
      void message.success({
        key: 'dlp-rule-operation', duration: 3, content: command.kind === 'create' ? 'Правило создано' :
          command.kind === 'delete' ? 'Правило удалено' : 'Правило обновлено',
      })
    },
    onSettled: () => {
      locked.current = false
      setToggling(undefined)
    },
  })

  if (query.isError) {
    const unavailable = denied(query.error)
    return <section className={styles.page} aria-label="Правила DLP">
      <DataState kind={unavailable ? 'denied' : 'error'}
        title={unavailable ? undefined : 'Не удалось загрузить правила DLP'}
        busy={query.isFetching} retryDenied retry={() => void query.refetch()} />
    </section>
  }
  if (query.isPending && query.errorUpdatedAt) {
    return <section className={styles.page} aria-label="Правила DLP"><Spin delay={150} /></section>
  }

  function run(command: Command) {
    if (locked.current) return
    locked.current = true
    mutation.mutate(command)
  }

  function open(next?: Dialog) {
    if (locked.current) return
    mutation.reset()
    setDialog(next)
  }

  function activitySwitch(rule: Rule) {
    return <Switch size="small" checked={rule.enabled} loading={toggling === rule.rule_id}
      className={styles.activitySwitch} classNames={{ indicator: styles.switchIndicator }}
      styles={{ indicator: { insetBlock: 0, marginBlock: 'auto' } }}
      disabled={mutation.isPending || (rule.source !== 'builtin' && rule.source !== 'custom')}
      aria-label={`Активно: ${ruleName(rule)}`} onChange={enabled => {
        if (locked.current) return
        setToggling(rule.rule_id)
        run({ kind: 'toggle', id: rule.rule_id, enabled })
      }} />
  }

  const columns: TableColumnsType<Rule> = [
    { title: 'Название', key: 'name', render: (_, rule) => <strong className={styles.rule}>{ruleName(rule)}</strong> },
    { title: 'Тип правила', key: 'type', className: styles.type, align: 'left', render: (_, rule) =>
      <span className={styles.typeLabel}>
        {rule.source === 'builtin' && <SafetyOutlined aria-hidden="true" />}
        {rule.source === 'custom' && <UserOutlined aria-hidden="true" />}
        <span>{ruleType(rule)}</span>
      </span> },
    { title: 'Активно', key: 'enabled', className: styles.active, align: 'center', render: (_, rule) => activitySwitch(rule) },
    { title: 'Действия', key: 'actions', className: styles.actionColumn, align: 'center', render: (_, rule) => {
      const fields = editableRule(rule)
      return <div className={styles.actions}>
        <RuleAction icon={<EyeOutlined />} label="Посмотреть подробности" name={ruleName(rule)}
          disabled={mutation.isPending} onClick={() => open({ kind: 'details', rule })} />
        {fields && <RuleAction icon={<EditOutlined />} label="Редактировать" name={ruleName(rule)} disabled={mutation.isPending}
          onClick={() => open({ kind: 'edit', rule, fields })} />}
        {rule.source === 'custom' && <RuleAction icon={<DeleteOutlined />} label="Удалить" name={ruleName(rule)}
          disabled={mutation.isPending} onClick={() => open({ kind: 'delete', rule })} />}
      </div>
    } },
  ]

  const detailRule = dialog?.kind === 'details' ?
    query.data?.items.find(rule => rule.rule_id === dialog.rule.rule_id) ?? dialog.rule : undefined
  const filteredRules = (query.data?.items ?? []).filter(rule => ruleMatches(rule, search))
  const pageSize = 10
  const pageCount = Math.max(1, Math.ceil(filteredRules.length / pageSize))
  const currentPage = Math.min(page, pageCount)
  const start = (currentPage - 1) * pageSize

  return <section className={styles.page} aria-label="Правила DLP">
    <div className={workspace.searchToolbar}>
      <div className={workspace.searchField}>
        <LibrarySearch value={search} label="Поиск правил" change={value => {
          setSearch(value)
          setPage(1)
        }} />
      </div>
      <Button type="primary" icon={<PlusOutlined />} disabled={query.isPending || mutation.isPending}
        onClick={() => open({ kind: 'create' })}>Создать правило</Button>
    </div>
    {!dialog && mutation.isError && <DataState inline kind={denied(mutation.error) ? 'denied' : 'error'}
      title="Не удалось обновить правило" description={mutationError(mutation.error)}>
      <Button type="text" loading={query.isFetching}
        onClick={() => { mutation.reset(); void query.refetch() }}>Повторить загрузку</Button>
    </DataState>}
    <div className={styles.table}>
      <Table<Rule> className={`${styles.tableViewport} ${scroll.scrollbar}`}
        size="small" tableLayout="fixed" rowKey="rule_id" columns={columns}
        dataSource={filteredRules.slice(start, start + pageSize)}
        loading={query.isPending} pagination={false}
        locale={{ emptyText: query.isPending ? null : <DataState inline kind="empty"
          title={search.trim() && query.data?.items.length ? 'Совпадений нет' : 'Правил пока нет'} /> }} />
    </div>
    <FilePager label="Страницы правил DLP" index={currentPage - 1} hasNext={currentPage < pageCount}
      busy={false} nextLabel="Вперёд" back={() => setPage(currentPage - 1)} next={() => setPage(currentPage + 1)} />
    {detailRule && <RuleDetails rule={detailRule} activity={activitySwitch(detailRule)}
      error={mutation.error} close={() => open()} />}
    {dialog?.kind === 'delete' && <Modal open centered title="Удалить правило DLP?"
      okText="Удалить" cancelText="Отмена" okButtonProps={{ danger: true }}
      confirmLoading={mutation.isPending} closable={!mutation.isPending} mask={{ closable: !mutation.isPending }}
      cancelButtonProps={{ disabled: mutation.isPending }} onCancel={() => open()}
      onOk={() => run({ kind: 'delete', id: dialog.rule.rule_id })}>
      <p className={styles.rule}>Правило «{ruleName(dialog.rule)}» будет удалено.</p>
      {mutation.isError && <DataState inline kind={denied(mutation.error) ? 'denied' : 'error'} title="Не удалось удалить правило"
        description={mutationError(mutation.error)} />}
    </Modal>}
    {(dialog?.kind === 'create' || dialog?.kind === 'edit') &&
      <RuleEditor fields={dialog.kind === 'edit' ? dialog.fields : undefined}
      busy={mutation.isPending} error={mutation.error} close={() => open()} submit={fields => {
        if (dialog.kind === 'create') run({ kind: 'create', fields })
        else {
          const definition = editDefinition(dialog.rule, fields)
          if (definition) run({ kind: 'update', id: dialog.rule.rule_id, definition })
          else open()
        }
      }} />}
  </section>
}
