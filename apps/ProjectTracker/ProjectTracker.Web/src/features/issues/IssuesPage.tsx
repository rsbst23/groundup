import CloseIcon from "@mui/icons-material/Close";
import OpenInFullIcon from "@mui/icons-material/OpenInFull";
import Button from "@mui/material/Button";
import FlagIcon from "@mui/icons-material/Flag";
import Box from "@mui/material/Box";
import IconButton from "@mui/material/IconButton";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import Tooltip from "@mui/material/Tooltip";
import Typography from "@mui/material/Typography";
import { useQuery } from "@tanstack/react-query";
import { useRouter } from "@tanstack/react-router";
import { useState } from "react";
import type { IssueDto } from "../../api/issues";
import type { ResolvedScopeDto } from "../../api/types";
import { ErrorPanel } from "../../components/ErrorPanel";
import {
  missingPermissionText,
  ProjectPermissionKeys,
} from "../access/permissions";
import type { ListSearch } from "../list/listSearch";
import { ListTable, type ListColumn } from "../list/ListTable";
import { useListView, usePageBack } from "../list/useListView";
import { handlePlainClick } from "../scopes/scopeHref";
import { useProjectCan } from "../shell/useProjectCan";
import { CreateIssueDialog } from "./CreateIssueDialog";
import { IssueDetail } from "./IssueDetail";
import { issuePageHref } from "./issueKeys";
import {
  issuePriorityLabel,
  issueStatusLabel,
  issueStatusOptions,
  issueTypeLabel,
} from "./issueLabels";
import {
  withListView,
  withSelectedIssue,
  type IssueListSearch,
} from "./issueSearch";
import { issuesQueryOptions } from "./issuesQuery";

/** The section's share of the page beside the list (D11); under `md` it takes the whole width. */
const SECTION_WIDTH = "40%";

interface IssuesPageProps {
  project: ResolvedScopeDto;
  organization: ResolvedScopeDto;
  search: IssueListSearch;
  /** Writes the search params to the address; `replace` while typing in the search box. */
  go: (search: IssueListSearch, replace: boolean) => void;
}

const columns: ListColumn<IssueDto>[] = [
  {
    label: "Key",
    sortField: "key",
    render: (issue) => (
      <Typography variant="body2" noWrap>
        {issue.key}
      </Typography>
    ),
  },
  { label: "Type", render: (issue) => issueTypeLabel(issue.type) },
  {
    label: "Title",
    sortField: "title",
    render: (issue) => (
      <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
        {issue.isFlagged && (
          <FlagIcon fontSize="inherit" color="error" aria-label="Flagged" />
        )}
        <span>{issue.title}</span>
      </Stack>
    ),
  },
  {
    label: "Status",
    sortField: "status",
    render: (issue) => issueStatusLabel(issue.status),
  },
  {
    label: "Priority",
    sortField: "priority",
    render: (issue) => issuePriorityLabel(issue.priority),
  },
  {
    label: "Assignee",
    sortField: "assigneeName",
    render: (issue) =>
      issue.assigneeName ?? (
        <Typography variant="body2" color="text.secondary" component="span">
          Unassigned
        </Typography>
      ),
  },
  {
    label: "Updated",
    sortField: "updatedAt",
    render: (issue) =>
      new Date(issue.updatedAt ?? issue.createdAt).toLocaleDateString(),
  },
];

/**
 * A project's issues (GU-92, R6.1, R6.2): the list, sortable, searchable by title or key and filtered by status, with
 * its view in the address. Clicking an issue opens it in a section of the page beside the list, which narrows, as
 * Jira's (D11); the address carries it (`?selectedIssue=WEB-12`), so a copied link opens the same view.
 */
export function IssuesPage({
  project,
  organization,
  search,
  go,
}: IssuesPageProps) {
  const projectId = project.scope.scopeId;
  const router = useRouter();
  const [creating, setCreating] = useState(false);
  const canCreate = useProjectCan(
    project,
    organization,
    ProjectPermissionKeys.IssuesCreate,
  );
  const view = useListView(search, (list: ListSearch, replace) =>
    go(withListView(search, list), replace),
  );
  const issues = useQuery(issuesQueryOptions(projectId, view.state));
  usePageBack(issues.data, issues.isPlaceholderData, view);
  const selected = search.selectedIssue;
  const open = selected !== undefined;
  // Opening and closing are history entries, so Back goes to the previous issue or closes the section
  const select = (key: string | undefined) =>
    go(withSelectedIssue(search, key), false);
  const fullPage = selected
    ? issuePageHref([organization.scope, ...organization.chain], selected)
    : null;

  return (
    <Box sx={{ display: "flex", alignItems: "flex-start", gap: open ? 2 : 0 }}>
      <Paper
        sx={{
          p: 3,
          flex: 1,
          minWidth: 0,
          display: { xs: open ? "none" : "block", md: "block" },
        }}
        aria-label="Issues"
        component="section"
      >
        <Stack
          direction="row"
          sx={{ justifyContent: "space-between", alignItems: "center" }}
        >
          <Typography variant="h6" component="h2">
            Issues
          </Typography>
          {canCreate ? (
            <Button variant="contained" onClick={() => setCreating(true)}>
              Create issue
            </Button>
          ) : (
            <Tooltip
              title={missingPermissionText(ProjectPermissionKeys.IssuesCreate)}
            >
              <span>
                <Button variant="contained" disabled>
                  Create issue
                </Button>
              </span>
            </Tooltip>
          )}
        </Stack>
        {issues.isError ? (
          <ErrorPanel error={issues.error} title="Could not load the issues" />
        ) : (
          <ListTable
            columns={columns}
            rows={issues.data?.items}
            rowKey={(issue) => issue.key}
            totalRecords={issues.data?.totalRecords ?? 0}
            state={view.state}
            onChange={view.change}
            searchLabel="Search title or key"
            statusOptions={issueStatusOptions}
            emptyText="No issues yet."
            onRowClick={(issue) => issue.key !== selected && select(issue.key)}
            selectedKey={selected ?? null}
          />
        )}
      </Paper>
      <Box
        component="section"
        aria-label={open ? `Issue ${selected}` : undefined}
        aria-hidden={!open}
        sx={(theme) => ({
          width: open ? { xs: "100%", md: SECTION_WIDTH } : 0,
          flexShrink: 0,
          overflow: "hidden",
          transition: theme.transitions.create("width", {
            duration: theme.transitions.duration.standard,
          }),
        })}
      >
        {open && (
          <Paper sx={{ p: 3 }}>
            <IssueDetail
              key={selected}
              issueKey={selected}
              project={project}
              organization={organization}
              onDeleted={() => select(undefined)}
              actions={
                <>
                  {fullPage && (
                    <Tooltip title="Open in full page">
                      <IconButton
                        aria-label="Open in full page"
                        href={router.buildLocation({ to: fullPage }).publicHref}
                        onClick={(event) =>
                          handlePlainClick(
                            event,
                            () => void router.navigate({ href: fullPage }),
                          )
                        }
                      >
                        <OpenInFullIcon />
                      </IconButton>
                    </Tooltip>
                  )}
                  <Tooltip title="Close">
                    <IconButton
                      aria-label="Close the issue"
                      onClick={() => select(undefined)}
                    >
                      <CloseIcon />
                    </IconButton>
                  </Tooltip>
                </>
              }
            />
          </Paper>
        )}
      </Box>
      {creating && (
        <CreateIssueDialog
          organization={organization}
          projectId={projectId}
          onClose={() => setCreating(false)}
        />
      )}
    </Box>
  );
}
