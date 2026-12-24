import type { Components, Theme } from '@mui/material/styles';
import { controlHeight, radius, shadow, tooltip } from './tokens';

/**
 * How MUI's components look in option A (GU-164, design §3), for every page at once. Colors come from `theme.vars`
 * (CSS variables), so one style serves both color schemes; where dark differs in more than color (a border instead of
 * a shadow), `theme.applyStyles('dark', …)` says so.
 */
export const components: Components<Omit<Theme, 'components'>> = {
  MuiCssBaseline: {
    styleOverrides: (theme) => ({
      body: { backgroundColor: theme.vars.palette.background.default },
      // Numbers line up in tables and lists
      'table, [role="grid"]': { fontVariantNumeric: 'tabular-nums' },
      '@media (prefers-reduced-motion: reduce)': {
        '*, *::before, *::after': { transitionDuration: '0.01ms !important', animationDuration: '0.01ms !important' },
      },
    }),
  },
  MuiButtonBase: {
    defaultProps: { disableRipple: true },
    styleOverrides: {
      root: ({ theme }) => ({
        '&.Mui-focusVisible, &:focus-visible': {
          outline: `2px solid ${theme.vars.palette.primary.main}`,
          outlineOffset: 2,
        },
      }),
    },
  },
  MuiButton: {
    defaultProps: { disableElevation: true },
    styleOverrides: {
      root: { borderRadius: radius.control, minHeight: controlHeight.medium, paddingBlock: 4, whiteSpace: 'nowrap' },
      sizeSmall: { minHeight: controlHeight.small, paddingBlock: 2 },
      sizeLarge: { minHeight: controlHeight.large },
    },
    variants: [
      {
        // Secondary actions: a neutral outline, as the mockups' (an outlined error button stays red)
        props: { variant: 'outlined', color: 'primary' },
        style: ({ theme }) => ({
          borderColor: theme.vars.palette.divider,
          color: theme.vars.palette.text.primary,
          '&:hover': { borderColor: theme.vars.palette.border.control, backgroundColor: theme.vars.palette.action.hover },
        }),
      },
    ],
  },
  MuiIconButton: {
    styleOverrides: {
      root: ({ theme }) => ({
        borderRadius: radius.control,
        '&:hover': { backgroundColor: theme.vars.palette.action.hover },
      }),
    },
  },
  MuiTextField: { defaultProps: { size: 'small' } },
  MuiSelect: { defaultProps: { size: 'small' } },
  MuiAutocomplete: { defaultProps: { size: 'small' } },
  MuiFormControl: { defaultProps: { size: 'small' } },
  MuiOutlinedInput: {
    styleOverrides: {
      root: ({ theme }) => ({
        borderRadius: radius.control,
        backgroundColor: theme.vars.palette.background.paper,
        '& .MuiOutlinedInput-notchedOutline': { borderColor: theme.vars.palette.border.control },
        '&:hover .MuiOutlinedInput-notchedOutline': { borderColor: theme.vars.palette.text.secondary },
        '&.Mui-focused .MuiOutlinedInput-notchedOutline': { borderColor: theme.vars.palette.primary.main, borderWidth: 2 },
        '&.Mui-error .MuiOutlinedInput-notchedOutline': { borderColor: theme.vars.palette.error.main },
      }),
    },
  },
  MuiTableCell: {
    styleOverrides: {
      root: ({ theme }) => ({ borderBottomColor: theme.vars.palette.divider, padding: '8px 12px' }),
      head: ({ theme }) => ({
        backgroundColor: theme.vars.palette.background.subtle,
        color: theme.vars.palette.text.secondary,
        fontSize: theme.typography.body2.fontSize,
        fontWeight: 500,
        whiteSpace: 'nowrap',
      }),
      sizeSmall: { padding: '6px 12px' },
    },
  },
  MuiTableRow: {
    styleOverrides: {
      root: ({ theme }) => ({
        '&.MuiTableRow-hover:hover': { backgroundColor: theme.vars.palette.action.hover },
        '&.Mui-selected, &.Mui-selected:hover': { backgroundColor: theme.vars.palette.primary.soft },
      }),
    },
  },
  MuiChip: {
    styleOverrides: {
      root: { borderRadius: radius.control, fontWeight: 500, height: 24 },
      sizeSmall: { height: 22 },
      outlined: ({ theme }) => ({ borderColor: theme.vars.palette.divider }),
      colorPrimary: ({ theme }) => ({
        backgroundColor: theme.vars.palette.primary.soft,
        color: theme.vars.palette.primary.onSoft,
      }),
    },
  },
  MuiPaper: {
    styleOverrides: {
      root: { backgroundImage: 'none' },
      rounded: { borderRadius: radius.surface },
      elevation1: ({ theme }) => ({
        border: `1px solid ${theme.vars.palette.divider}`,
        boxShadow: shadow.card,
        ...theme.applyStyles('dark', { boxShadow: 'none' }),
      }),
    },
  },
  MuiCard: { defaultProps: { elevation: 1 } },
  MuiPopover: {
    styleOverrides: {
      paper: ({ theme }) => ({
        border: `1px solid ${theme.vars.palette.divider}`,
        borderRadius: radius.surface,
        boxShadow: shadow.menu,
        ...theme.applyStyles('dark', { boxShadow: 'none' }),
      }),
    },
  },
  MuiMenu: {
    styleOverrides: {
      list: { padding: 4 },
    },
  },
  MuiMenuItem: {
    styleOverrides: {
      root: ({ theme }) => ({
        fontSize: theme.typography.body1.fontSize,
        minHeight: controlHeight.medium,
        borderRadius: radius.control,
        '&.Mui-selected, &.Mui-selected:hover': { backgroundColor: theme.vars.palette.action.selected },
      }),
    },
  },
  MuiListItemButton: {
    styleOverrides: {
      root: ({ theme }) => ({
        borderRadius: radius.control,
        '&.Mui-selected, &.Mui-selected:hover': { backgroundColor: theme.vars.palette.action.selected, fontWeight: 600 },
      }),
    },
  },
  MuiDialog: {
    styleOverrides: {
      paper: ({ theme }) => ({
        borderRadius: radius.surface,
        border: `1px solid ${theme.vars.palette.divider}`,
        backgroundImage: 'none',
      }),
    },
  },
  MuiDialogTitle: {
    styleOverrides: {
      root: ({ theme }) => ({ ...theme.typography.h6 }),
    },
  },
  MuiTabs: {
    styleOverrides: {
      root: { minHeight: 40 },
      indicator: ({ theme }) => ({ height: 2, backgroundColor: theme.vars.palette.primary.main }),
    },
  },
  MuiTab: {
    styleOverrides: {
      root: ({ theme }) => ({
        minHeight: 40,
        fontWeight: 500,
        color: theme.vars.palette.text.secondary,
        '&.Mui-selected': { color: theme.vars.palette.text.primary },
      }),
    },
  },
  MuiAlert: {
    styleOverrides: {
      root: { borderRadius: radius.surface },
      standard: { border: '1px solid currentColor', borderColor: 'color-mix(in srgb, currentColor 25%, transparent)' },
    },
  },
  MuiTooltip: {
    styleOverrides: {
      tooltip: ({ theme }) => ({
        backgroundColor: tooltip.light.background,
        color: tooltip.light.text,
        fontSize: theme.typography.caption.fontSize,
        borderRadius: radius.control,
        ...theme.applyStyles('dark', { backgroundColor: tooltip.dark.background, color: tooltip.dark.text }),
      }),
      arrow: ({ theme }) => ({
        color: tooltip.light.background,
        ...theme.applyStyles('dark', { color: tooltip.dark.background }),
      }),
    },
  },
  MuiAppBar: {
    defaultProps: { color: 'inherit', elevation: 0 },
    styleOverrides: {
      root: ({ theme }) => ({
        backgroundColor: theme.vars.palette.background.paper,
        color: theme.vars.palette.text.primary,
        borderBottom: `1px solid ${theme.vars.palette.divider}`,
      }),
    },
  },
  MuiLink: {
    defaultProps: { underline: 'hover' },
  },
  MuiDivider: {
    styleOverrides: {
      root: ({ theme }) => ({ borderColor: theme.vars.palette.divider }),
    },
  },
};
