import { DeleteOutlined, EditOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { App, Button, Form, Input, Modal, Spin, Table, theme } from 'antd'
import { useState } from 'react'
import { DataState } from '../../../shared/ui/DataState'
import workspace from '../../../app/components/WorkspacePage.module.css'
import { ApiError } from '../../../api/errors'
import scroll from '../../chats/components/ChatScrollbar.module.css'
import { useChatGeneration } from '../../chats/model/ChatGenerationProvider'
import fileStyles from '../../files/components/Attachments.module.css'
import { FilePager } from '../../files/components/FilePager'
import { LibrarySearch } from '../../files/components/LibraryFilters'
import { denied } from '../../files/model/useFileInfo'
import { skillsApi, type Skill, type SkillInput } from '../api/skillsApi'
import { skillInstructionRule } from '../model/skillInstruction'
import { skillInfoKey, skillsListKey, useSkillCatalog } from '../model/useSkillCatalog'
import styles from './Skills.module.css'

function SkillEditor({ user, id, close }: { user: string, id?: string, close: () => void }) {
  const { message } = App.useApp()
  const { token } = theme.useToken()
  const client = useQueryClient()
  const { drafts } = useChatGeneration()
  const detail = useQuery({
    queryKey: skillInfoKey(user, id ?? ''), queryFn: ({ signal }) => skillsApi.info(id!, signal),
    enabled: !!id, retry: false, refetchOnMount: 'always',
  })
  const original = detail.data
  const save = useMutation({
    mutationFn: (values: SkillInput) => {
      if (!id) return skillsApi.create(values)
      return skillsApi.update(id, {
        ...(values.name !== original?.name && { name: values.name }),
        ...(values.text !== original?.text && { text: values.text }),
      })
    },
    retry: false,
    onSuccess: skill => {
      client.setQueryData(skillInfoKey(user, skill.skill_id), skill)
      drafts.renameSkill(skill)
      void client.invalidateQueries({ queryKey: skillsListKey(user) })
      void message.success(id ? 'Скилл успешно изменён' : 'Скилл успешно создан', 3)
      close()
    },
  })
  return <Modal open centered title={id ? 'Редактировать скилл' : 'Новый скилл'} footer={null}
    onCancel={() => { if (!save.isPending) close() }}>
    {id && detail.isError ? <DataState inline kind={denied(detail.error) ? 'denied' : 'error'} title="Не удалось открыть скилл"
      retry={() => detail.refetch()} /> : id && (!original || !detail.isFetchedAfterMount) ? <Spin delay={150} /> :
      <Form<SkillInput> layout="vertical" initialValues={{ name: original?.name ?? '', text: original?.text ?? '' }}
        onFinish={values => {
          if (save.isPending) return
          if (id && values.name === original?.name && values.text === original?.text) close()
          else save.mutate(values)
        }}>
        <Form.Item name="name" label="Название" rules={[{ required: true, message: 'Укажите название' }]}>
          <Input autoFocus />
        </Form.Item>
        <Form.Item name="text" label="Текстовая инструкция" rules={[skillInstructionRule]} extra={!id &&
          <small style={{ color: token.colorTextSecondary }}>
            Инструкция будет применяться к запросу при выборе этого скилла в чате.
          </small>}>
          <Input.TextArea classNames={{ textarea: scroll.scrollbar }} autoSize={{ minRows: 4, maxRows: 12 }} />
        </Form.Item>
        {save.isError && <DataState inline kind={denied(save.error) ? 'denied' : 'error'} title="Не удалось сохранить скилл"
          description={save.error instanceof ApiError && save.error.status && save.error.status < 500 && !denied(save.error)
            ? save.error.dto?.message : undefined} />}
        <div className={fileStyles.pickerFooter}>
          <Button onClick={close} disabled={save.isPending}>Отмена</Button>
          <Button type="primary" htmlType="submit" loading={save.isPending}>Сохранить</Button>
        </div>
      </Form>}
  </Modal>
}

export function SkillsPage({ user }: { user: string }) {
  const { message } = App.useApp()
  const client = useQueryClient()
  const { drafts } = useChatGeneration()
  const [editor, setEditor] = useState<{ id?: string }>()
  const [target, setTarget] = useState<Skill>()
  const { query, page, empty, search, setSearch, retry } = useSkillCatalog(user)
  const deletion = useMutation({
    mutationFn: skillsApi.remove, retry: false,
    onSettled: async (_, error, id) => {
      if (!error || (error instanceof ApiError && error.status === 404)) {
        drafts.forgetSkill(id)
        client.removeQueries({ queryKey: skillInfoKey(user, id) })
        setTarget(undefined)
        if (!error) void message.success('Скилл успешно удалён', 3)
      }
      await client.invalidateQueries({ queryKey: skillsListKey(user) })
    },
  })
  if (query.isError) {
    const unavailable = denied(query.error)
    return <section className={fileStyles.library} aria-label="Личные скиллы">
      <DataState kind={unavailable ? 'denied' : 'error'}
        title={unavailable ? undefined : 'Не удалось загрузить скиллы'} retry={retry} busy={query.isFetching} retryDenied />
    </section>
  }
  if (query.isPending && query.errorUpdatedAt) {
    return <section className={fileStyles.library} aria-label="Личные скиллы">
      <div className={fileStyles.failure}><Spin delay={150} /></div>
    </section>
  }
  return <section className={fileStyles.library} aria-label="Личные скиллы">
    <div className={workspace.searchToolbar}>
      <div className={workspace.searchField}>
        <LibrarySearch label="Поиск по названию скилла" value={search} change={setSearch} />
      </div>
      <Button type="primary" icon={<PlusOutlined />}
        onClick={() => setEditor({})}>Создать скилл</Button>
    </div>
    {!target && deletion.isError && <DataState inline kind="denied" title="Скилл уже недоступен" />}
    {query.isPending ? <div className={fileStyles.failure}><Spin delay={150} /></div> :
      query.data && <>
        <div className={fileStyles.table}>
          <Table<Skill> tableLayout="fixed" rowKey="skill_id" dataSource={page.items} pagination={false} size="small"
            locale={{ emptyText: <DataState inline kind="empty" title={empty} /> }}
            columns={[
              { title: 'Название', render: (_, skill) => <span className={styles.name}>{skill.name}</span> },
              { title: 'Действия', align: 'center', width: 'var(--file-actions-width)', render: (_, skill) =>
                <div className={fileStyles.actions}>
                  <Button type="text" size="small" icon={<EditOutlined />} title="Открыть и редактировать"
                    aria-label={'Открыть скилл ' + skill.name} onClick={() => setEditor({ id: skill.skill_id })} />
                  <Button type="text" size="small" icon={<DeleteOutlined />} title="Удалить скилл"
                    aria-label={'Удалить скилл ' + skill.name} onClick={() => { deletion.reset(); setTarget(skill) }} />
                </div> },
            ]} />
        </div>
        <FilePager {...page} label="Страницы скиллов" />
      </>}
    {editor && <SkillEditor user={user} id={editor.id} close={() => setEditor(undefined)} />}
    {target && <Modal open centered title="Удалить скилл?" okText="Удалить" cancelText="Отмена"
      okButtonProps={{ danger: true, disabled: denied(deletion.error) }}
      confirmLoading={deletion.isPending} onCancel={() => { if (!deletion.isPending) setTarget(undefined) }}
      onOk={() => { if (!deletion.isPending && !denied(deletion.error)) deletion.mutate(target.skill_id) }}>
      <p className={styles.name}>{target.name}</p>
      {deletion.isError && <DataState inline kind={denied(deletion.error) ? 'denied' : 'error'} title="Удаление не подтверждено" />}
    </Modal>}
  </section>
}
