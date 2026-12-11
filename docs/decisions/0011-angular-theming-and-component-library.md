# 0011 — Angular theming and component library

- **Status:** Accepted
- **Date:** 2026-12-11
- **Owners / reviewers:** Product owner

## Context

The Angular application needs a consistent, brandable UI across Product Admin and tenant workspaces. The component library and theme system must be open source and usable without a paid theme license.

## Decision

- Use Angular Material as the shared Angular component library. It is published under the MIT License.
- Define the product theme in application-owned Sass: color palettes, typography, density, and component overrides. Do not make paid theme products or proprietary components a runtime/build dependency.
- Keep application styling expressed through shared design tokens and theme configuration instead of per-screen hardcoded colors. This allows a later brand refresh without rewriting individual workflows.
- Use Angular Material as the accessible interaction foundation; review the final app theme and each form/table/dialog for keyboard use, contrast, and responsive behavior.

## Consequences

- The UI follows Material interaction patterns while allowing product-specific colors and typography.
- The first Angular scaffold should include an app theme entry point and shared layout tokens before feature screens are built.
- Re-evaluate the component library only through a recorded decision if a required component cannot be met with the open-source package.

## References

- [Angular Material theming guide](https://material.angular.dev/guide/theming-your-components)
- [Angular Components MIT license](https://github.com/angular/components/blob/main/LICENSE)
