import { Select, type SelectProps } from 'antd'

type Props = Pick<SelectProps<string>, 'className' | 'aria-label' | 'placeholder' | 'value' |
  'options' | 'disabled' | 'loading' | 'onChange'>

export function SearchableFilter(props: Props) {
  return <Select<string> {...props} allowClear showSearch={{ optionFilterProp: 'label' }} />
}
