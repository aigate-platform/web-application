import { ReloadOutlined, SearchOutlined } from '@ant-design/icons'
import { Button, Input, Select } from 'antd'
import { matchesName } from '../model/library'
import styles from './Attachments.module.css'

export interface Filters {
  id?: string
  search: string
}

export function LibrarySearch({ value, change, label = 'Поиск по названию файла' }: {
  value: string, change: (value: string) => void, label?: string
}) {
  return <Input prefix={<SearchOutlined />} allowClear placeholder={label}
    aria-label={label} value={value} onChange={event => change(event.target.value)} />
}

export function LibraryFilters({ projects, value, change, options, more, loading, error }: {
  projects?: boolean, value: Filters, change: (value: Filters) => void,
  options: { value: string, label: string }[], more?: () => void, loading: boolean, error: boolean
}) {
  const all = projects ? 'Все проекты' : 'Все чаты'
  return <div className={styles.controls}>
    <LibrarySearch value={value.search} change={search => change({ ...value, search })} />
    <Select aria-label={projects ? 'Проект' : 'Чат'} placeholder={all} allowClear
      loading={loading} value={value.id} options={[{ value: '', label: all }, ...options]}
      showSearch={{ filterOption: (input, option) => matchesName(String(option?.label ?? ''), input) }}
      notFoundContent={more ? 'Совпадений среди загруженных нет' : 'Нет совпадений'}
      onChange={id => change({ ...value, id: id || undefined })}
      popupRender={menu => <>{menu}{more && <Button type="text" block loading={loading}
        onMouseDown={event => event.preventDefault()} onClick={more}>
        {error ? 'Повторить' : projects ? 'Ещё проекты' : 'Ещё чаты'}
      </Button>}</>} />
    <Button type="text" icon={<ReloadOutlined />} disabled={!value.search && !value.id}
      onClick={() => change({ search: '' })}>Сбросить</Button>
  </div>
}
