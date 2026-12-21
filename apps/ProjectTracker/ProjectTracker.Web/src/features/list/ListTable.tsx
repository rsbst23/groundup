import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import InputAdornment from '@mui/material/InputAdornment';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TablePagination from '@mui/material/TablePagination';
import TableRow from '@mui/material/TableRow';
import TableSortLabel from '@mui/material/TableSortLabel';
import TextField from '@mui/material/TextField';
import InfoOutlinedIcon from '@mui/icons-material/InfoOutlined';
import SearchIcon from '@mui/icons-material/Search';
import Tooltip from '@mui/material/Tooltip';
import { useState, type ReactNode } from 'react';
import { ColumnFilterButton, FilterChips, type FilterChange, type PeopleSource } from './ColumnFilter';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from './debounce';
import { capMessage, isActive, type ListFilter } from './listFilters';
import { DEFAULT_PAGE_SIZE, nextSort, parseSort, type ListState } from './listSearch';

/** The page sizes a list offers (GU-92B); the API returns at most 100. */
const PAGE_SIZE_OPTIONS = [25, 50, 100];

/** A column. With `sortField` (the API's field name) its header sorts the list. */
export interface ListColumn<T> {
  label: string;
  /** What the column means, shown in a tooltip on an info icon next to the header. */
  help?: string;
  render: (row: T) => ReactNode;
  sortField?: string;
  align?: 'left' | 'right';
  /** The `param` of one of the list's `columnFilters`: the column's header gets its funnel (GU-92B). */
  filter?: string;
}

/** A status the filter offers: the enum number and its label. */
export interface StatusOption {
  value: number;
  label: string;
}

export interface ListTableProps<T> {
  columns: ListColumn<T>[];
  /** The page's rows; undefined while the first page loads. */
  rows: T[] | undefined;
  rowKey: (row: T) => string;
  totalRecords: number;
  state: ListState;
  /** A new view. `replace` is true while typing in the search box, so each key press is not a history entry. */
  onChange: (state: ListState, options?: { replace?: boolean }) => void;
  /** What the search covers, for the box's label ("Search email"). Omit to hide the box. */
  searchLabel?: string;
  /** The status filter's options. Omit to hide the filter. */
  statusOptions?: StatusOption[];
  /** The status filter's label; "Status" unless the list filters something else by number (an effect). */
  statusLabel?: string;
  /** Other filters (for example a module select), shown next to the search box; the page keeps their state. */
  filters?: ReactNode;
  emptyText: string;
  /** Makes each row clickable (for example to open a details panel). */
  onRowClick?: (row: T) => void;
  /** The key of the row shown as selected. */
  selectedKey?: string | null;
  /** The list's column filters (GU-92B), the same ones its route's address schema was built from. */
  columnFilters?: readonly ListFilter[];
  /** The people of each member filter, by its `param`: the page knows the scope. */
  people?: Record<string, PeopleSource>;
  /** The page size the API used (the response's `pageSize`); it may be smaller than the address asked for. */
  pageSize?: number;
}

/**
 * A paged table whose view (page, sort, search, status) is a {@link ListState} the page keeps in the
 * URL (GU-98). Sorting, searching and filtering run on the server; changing the search or the status
 * goes back to page 1.
 */
export function ListTable<T>({
  columns,
  rows,
  rowKey,
  totalRecords,
  state,
  onChange,
  searchLabel,
  statusOptions,
  statusLabel = 'Status',
  filters,
  emptyText,
  onRowClick,
  selectedKey,
  columnFilters = [],
  people,
  pageSize,
}: ListTableProps<T>) {
  const filterByParam = new Map(columnFilters.map((filter) => [filter.param, filter]));
  const filtered = columnFilters.some((filter) => isActive(state.filters?.[filter.param]));
  const rowsPerPage = pageSize ?? state.pageSize ?? DEFAULT_PAGE_SIZE;
  const cap = capMessage(state.pageSize, pageSize);
  // A filter change goes back to page 1; typing in a contains box replaces the history entry
  const changeFilter: FilterChange = (param, value, options) => {
    const filters = { ...state.filters };
    if (value === undefined) {
      delete filters[param];
    } else {
      filters[param] = value;
    }
    onChange({ ...state, filters, page: 1 }, options);
  };
  const sorted = parseSort(state.sort);

  // The box shows what is typed at once; the list follows after the debounce
  const [typed, setTyped] = useState(state.q ?? '');
  const [shownQ, setShownQ] = useState(state.q);
  if (shownQ !== state.q) {
    // The view changed from outside (back button, a link): show its search term
    setShownQ(state.q);
    setTyped(state.q ?? '');
  }
  const search = useDebouncedCallback((value: string) => {
    const q = value.trim() || undefined;
    if (q !== state.q) {
      setShownQ(q);
      onChange({ ...state, q, page: 1 }, { replace: true });
    }
  }, SEARCH_DEBOUNCE_MS);

  return (
    <>
      {(searchLabel || statusOptions || filters) && (
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ my: 2 }}>
          {searchLabel && (
            <TextField
              size="small"
              label={searchLabel}
              value={typed}
              onChange={(event) => {
                setTyped(event.target.value);
                search.call(event.target.value);
              }}
              slotProps={{
                input: {
                  startAdornment: (
                    <InputAdornment position="start">
                      <SearchIcon fontSize="small" />
                    </InputAdornment>
                  ),
                },
              }}
              sx={{ minWidth: 260 }}
            />
          )}
          {statusOptions && (
            <TextField
              select
              size="small"
              label={statusLabel}
              value={state.status === undefined ? '' : String(state.status)}
              onChange={(event) => {
                const value = event.target.value;
                onChange({ ...state, status: value === '' ? undefined : Number(value), page: 1 });
              }}
              sx={{ minWidth: 160 }}
            >
              <MenuItem value="">All</MenuItem>
              {statusOptions.map((option) => (
                <MenuItem key={option.value} value={String(option.value)}>
                  {option.label}
                </MenuItem>
              ))}
            </TextField>
          )}
          {filters}
        </Stack>
      )}

      <FilterChips
        filters={columns.flatMap((column) => (column.filter && filterByParam.has(column.filter) ? [filterByParam.get(column.filter)!] : []))}
        values={state.filters}
        onChange={changeFilter}
        onClearAll={() => onChange({ ...state, filters: {}, page: 1 })}
        people={people}
      />
      {cap && (
        <Alert severity="info" sx={{ mb: 1 }}>
          {cap}
        </Alert>
      )}
      {/* Narrower cells than MUI's 16px (GU-92B): with a funnel in each header, a list of nine columns fits a laptop */}
      <Table size="small" sx={{ '& th, & td': { px: 1 } }}>
        <TableHead>
          <TableRow>
            {columns.map((column) => {
              const active = column.sortField !== undefined && sorted?.field === column.sortField;
              return (
                <TableCell
                  key={column.label}
                  align={column.align}
                  sortDirection={active ? sorted!.direction : false}
                >
                  {/* The title, its funnel and its help stay on one line (GU-92B) */}
                  <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', whiteSpace: 'nowrap' }}>
                    {column.sortField ? (
                      <TableSortLabel
                        active={active}
                        direction={active ? sorted!.direction : 'asc'}
                        onClick={() => onChange({ ...state, sort: nextSort(state.sort, column.sortField!), page: 1 })}
                      >
                        {column.label}
                      </TableSortLabel>
                    ) : (
                      column.label
                    )}
                    {column.filter && filterByParam.has(column.filter) && (
                      <ColumnFilterButton
                        filter={filterByParam.get(column.filter)!}
                        value={state.filters?.[column.filter]}
                        onChange={changeFilter}
                        people={people?.[column.filter]}
                      />
                    )}
                    {column.help && (
                      <Tooltip title={column.help}>
                        <InfoOutlinedIcon
                          fontSize="inherit"
                          aria-label={`About ${column.label}`}
                          sx={{ ml: 0.5, verticalAlign: 'middle', color: 'text.secondary' }}
                        />
                      </Tooltip>
                    )}
                  </Box>
                </TableCell>
              );
            })}
          </TableRow>
        </TableHead>
        <TableBody>
          {rows === undefined && (
            <TableRow>
              <TableCell colSpan={columns.length}>Loading…</TableCell>
            </TableRow>
          )}
          {rows?.length === 0 && (
            <TableRow>
              <TableCell colSpan={columns.length}>{state.q || state.status !== undefined || filtered ? 'Nothing matches.' : emptyText}</TableCell>
            </TableRow>
          )}
          {rows?.map((row) => (
            <TableRow
              key={rowKey(row)}
              hover={onRowClick !== undefined}
              selected={selectedKey !== undefined && selectedKey === rowKey(row)}
              onClick={onRowClick ? () => onRowClick(row) : undefined}
              sx={onRowClick ? { cursor: 'pointer' } : undefined}
            >
              {columns.map((column) => (
                <TableCell key={column.label} align={column.align}>
                  {column.render(row)}
                </TableCell>
              ))}
            </TableRow>
          ))}
        </TableBody>
      </Table>
      {rows !== undefined && (
        <TablePagination
          component="div"
          count={totalRecords}
          page={Math.min(state.page - 1, Math.max(0, Math.ceil(totalRecords / rowsPerPage) - 1))}
          rowsPerPage={rowsPerPage}
          // The size in force is offered even when it is not one of the three (a link asked for another)
          rowsPerPageOptions={PAGE_SIZE_OPTIONS.includes(rowsPerPage) ? PAGE_SIZE_OPTIONS : [...PAGE_SIZE_OPTIONS, rowsPerPage].sort((a, b) => a - b)}
          onPageChange={(_, next) => onChange({ ...state, page: next + 1 })}
          onRowsPerPageChange={(event) => onChange({ ...state, pageSize: Number(event.target.value), page: 1 })}
        />
      )}
    </>
  );
}
