import { ThunderboltOutlined } from '@ant-design/icons'
import { Button, Checkbox, Empty, Modal, Spin, Tag } from 'antd'
import { useState } from 'react'
import { LoadError } from '../../../app/components/LoadError'
import { FilePager } from '../../files/components/FilePager'
import { LibrarySearch } from '../../files/components/LibraryFilters'
import { denied } from '../../files/model/useFileInfo'
import type { SkillChoice } from '../api/skillsApi'
import { useSkillCatalog } from '../model/useSkillCatalog'
import styles from './Skills.module.css'

export function SkillTags({ selected, unavailable, remove, disabled }: {
  selected: readonly SkillChoice[], unavailable: (id: string) => boolean, remove: (id: string) => void, disabled?: boolean
}) {
  if (!selected.length) return null
  return <div className={styles.tags} aria-label="Выбранные скиллы">
    {selected.map(({ skill_id, name }) => <Tag key={skill_id} color={unavailable(skill_id) ? 'error' : undefined}
      closable={!disabled && { 'aria-label': 'Убрать скилл ' + name }}
      onClose={event => { event.preventDefault(); remove(skill_id) }}>
      {name}{unavailable(skill_id) && ' (недоступен)'}
    </Tag>)}
  </div>
}

function Picker({ user, selected, unavailable, apply, close }: {
  user: string, selected: readonly SkillChoice[], unavailable: (id: string) => boolean,
  apply: (next: SkillChoice[]) => void, close: () => void
}) {
  const { query, page, empty, search, setSearch, retry } = useSkillCatalog(user)
  const [picked, setPicked] = useState([...selected])
  const remove = (id: string) => setPicked(current => current.filter(skill => skill.skill_id !== id))
  return <Modal open centered className={styles.picker} title="Выбрать скиллы" onCancel={close} okText="Применить" cancelText="Отмена"
    okButtonProps={{ disabled: denied(query.error) }} onOk={() => apply(picked)}>
    <LibrarySearch label="Поиск по названию скилла" value={search} change={setSearch} />
    <SkillTags selected={picked} unavailable={unavailable} remove={remove} />
    {query.isPending ? <Spin delay={150} /> : query.isError ?
      <LoadError compact denied={denied(query.error)} title="Не удалось загрузить скиллы" retry={retry} /> :
      <div className={styles.choices} key={page.index + ':' + search}>
        {!page.items.length && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={empty} />}
        {page.items.map(({ skill_id, name }) => <Checkbox key={skill_id} disabled={unavailable(skill_id)}
          checked={picked.some(skill => skill.skill_id === skill_id)}
          onChange={event => {
            if (event.target.checked) {
              setPicked(current => current.some(skill => skill.skill_id === skill_id) ? current : [...current, { skill_id, name }])
            } else remove(skill_id)
          }}>{name}</Checkbox>)}
      </div>}
    {!query.isError && <FilePager {...page} label="Страницы скиллов" />}
  </Modal>
}

export function SkillPickerButton({ user, selected, unavailable, apply, disabled }: {
  user: string, selected: readonly SkillChoice[], unavailable: (id: string) => boolean,
  apply: (next: SkillChoice[]) => void, disabled: boolean
}) {
  const [open, setOpen] = useState(false)
  return <>
    <Button title="Скиллы" aria-label="Скиллы" type="text" icon={<ThunderboltOutlined />} disabled={disabled}
      onClick={() => setOpen(true)} />
    {open && !disabled && <Picker user={user} selected={selected} unavailable={unavailable}
      close={() => setOpen(false)} apply={next => { apply(next); setOpen(false) }} />}
  </>
}
