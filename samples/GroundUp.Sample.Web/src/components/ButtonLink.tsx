import Button from '@mui/material/Button';
import { createLink } from '@tanstack/react-router';

/** An MUI button that navigates with the router, so its targets are type-checked. */
export const ButtonLink = createLink(Button);
