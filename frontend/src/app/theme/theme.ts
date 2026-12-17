import type { ThemeConfig } from 'antd'

const primary = '#822644'
export const navigation = '#E7DFEE'
const selected = '#F8F3FA'
const surface = '#FFFDFF'

export const sidebar = { width: 204, collapsedWidth: 64 }

export const theme: ThemeConfig = {
  token: {
    colorPrimary: primary,
    colorPrimaryBg: selected,
    colorPrimaryHover: '#682037',
    colorBgLayout: '#F2EFF4',
    colorBgContainer: surface,
    colorText: '#282231',
    colorTextSecondary: '#595169',
    colorBorderSecondary: '#DFD5E7',
    fontFamily: '"IBM Plex Sans", system-ui, sans-serif',
    fontSize: 14,
    lineHeight: 22 / 14,
    controlHeight: 32,
    controlHeightLG: 40,
    borderRadius: 6,
  },
  components: {
    Layout: { siderBg: navigation, headerBg: surface, headerHeight: 50, headerPadding: '0 16px 0 24px' },
    Menu: {
      itemBg: navigation,
      itemSelectedBg: selected,
      itemSelectedColor: primary,
      itemHeight: 44,
      itemMarginBlock: 6,
      itemMarginInline: 10,
      iconSize: 16,
      collapsedWidth: sidebar.collapsedWidth,
    },
    Button: { fontWeight: 600 },
  },
}
