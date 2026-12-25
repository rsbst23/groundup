import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { FolderKanban, FileText } from 'lucide-react';
import type { MouseEvent, ReactNode } from 'react';
import { iconSize } from '../../theme/tokens';
import { matchParts, type SearchRow as Row } from './searchModel';

interface SearchRowProps {
  row: Row;
  /** What the person typed, to show the matching words heavier. */
  query: string;
  selected: boolean;
  onOpen: (event: MouseEvent<HTMLElement>, row: Row) => void;
  /** The mouse moved over the row (not entered: scrolling does not steal the keyboard's choice). */
  onHover: (row: Row) => void;
}

/** The words typed, in a heavier weight (never a color alone, never HTML). */
function Highlighted({ text, query }: { text: string; query: string }) {
  return (
    <>
      {matchParts(text, query).map((part, index) =>
        part.match ? (
          <Box key={index} component="strong" sx={{ fontWeight: 700 }}>
            {part.text}
          </Box>
        ) : (
          part.text
        ),
      )}
    </>
  );
}

/** What a row shows: its icon, its text and its second line. */
function content(row: Row, query: string): { icon: ReactNode; primary: ReactNode; secondary: ReactNode } {
  switch (row.kind) {
    case 'issue':
      return {
        icon: <FileText size={iconSize.inline} />,
        primary: (
          <>
            <Box component="span" sx={{ fontFamily: 'fontFamilyMono', mr: 1 }}>
              <Highlighted text={row.key} query={query} />
            </Box>
            <Highlighted text={row.title} query={query} />
          </>
        ),
        secondary: row.projectName,
      };
    case 'project':
      return {
        icon: <FolderKanban size={iconSize.inline} />,
        primary: <Highlighted text={row.name} query={query} />,
        secondary: (
          <Box component="span" sx={{ fontFamily: 'fontFamilyMono' }}>
            <Highlighted text={row.key} query={query} />
          </Box>
        ),
      };
    case 'page': {
      const Icon = row.page.icon;
      return { icon: <Icon size={iconSize.inline} />, primary: <Highlighted text={row.label} query={query} />, secondary: row.area };
    }
    case 'all-issues':
      return { icon: <FileText size={iconSize.inline} />, primary: 'View all issues', secondary: null };
    case 'all-projects':
      return { icon: <FolderKanban size={iconSize.inline} />, primary: 'View all projects', secondary: null };
  }
}

/** One option of the results: a link (so a middle click opens a new tab), with its kind's icon. */
export function SearchRow({ row, query, selected, onOpen, onHover }: SearchRowProps) {
  const { icon, primary, secondary } = content(row, query);
  return (
    <Box
      component="a"
      id={row.id}
      role="option"
      aria-selected={selected}
      href={row.href}
      tabIndex={-1}
      onClick={(event: MouseEvent<HTMLElement>) => onOpen(event, row)}
      onMouseMove={() => onHover(row)}
      sx={{
        display: 'flex',
        alignItems: 'center',
        gap: 1.5,
        px: 2,
        py: 1,
        color: selected ? 'primary.onSoft' : 'text.primary',
        bgcolor: selected ? 'primary.soft' : 'transparent',
        textDecoration: 'none',
        // A bar as well as a color, so the choice is clear in both schemes
        borderLeft: 2,
        borderLeftStyle: 'solid',
        borderLeftColor: selected ? 'primary.main' : 'transparent',
        cursor: 'pointer',
      }}
    >
      <Box component="span" sx={{ display: 'inline-flex', color: 'inherit' }}>
        {icon}
      </Box>
      <Typography component="span" variant="body2" noWrap sx={{ flex: 1, minWidth: 0, color: 'inherit' }}>
        {primary}
      </Typography>
      {secondary && (
        <Typography component="span" variant="caption" noWrap sx={{ color: selected ? 'primary.onSoft' : 'text.secondary', flexShrink: 0, maxWidth: '40%' }}>
          {secondary}
        </Typography>
      )}
    </Box>
  );
}
