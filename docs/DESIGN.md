# Kestrel — design

## Standards

| Standard | How Kestrel meets it |
|---|---|
| ISO 9241-210 human-centred design | Mock-up, review, build, test on a real machine, every phase |
| ISO 9241-110 interaction principles | Suitable for the task (one-click care), self-descriptive (every entry explained), conforms to expectations (Windows patterns), controllable (cancel, delay), error-tolerant (preview + undo), learnable |
| ISO 9241-112 information presentation | Summary first, details on demand; colour never carries meaning alone |
| ISO 9241-125 visual presentation | Type scale, 4 px grid, contrast, spacing |
| ISO 9241-171 software accessibility | Full keyboard use, screen readers, honours text scaling, high contrast and reduced motion |
| ISO/IEC 40500 (WCAG 2.2 AA) | Text ≥ 4.5:1, UI ≥ 3:1, targets ≥ 32 px, visible focus, no timeouts |
| ISO/IEC 25010 quality | Cold start < 1.5 s, scan < 3 s, zero data loss |
| Fluent 2 / Windows app guidelines | Mica, Segoe UI Variable, Fluent icons, 4/8 px radii |

## Responsive layout

| Width | Layout |
|---|---|
| ≥ 1280 | Navigation rail open (220), list + detail side by side, 3 cards per row |
| 800–1279 | Rail collapses to icons (56), detail below the list, 2 cards |
| < 800 | Rail stays icons, single column, secondary columns hidden |

Priority of columns when space shrinks: name → state → impact → source → publisher → path.
Per-monitor DPI, text scaling to 225 %, minimum window 640 × 480, Snap layouts.

## Tokens

* Accent: kestrel rufous — `#E38652` on dark, `#993613` on light (both pass 4.5:1 on their surfaces).
* Status: success / caution / critical / info, always with an icon or word.
* Type: Display 28, Title 20, Subtitle 16, Body 14, Caption 12.
* Spacing: 4, 8, 12, 16, 24, 32.
* Motion: 150–250 ms; off when Windows "Animation effects" is off.

## Components

NavRail, StatCard, HealthRing, EntryRow, DetailPane, Badge, PreviewList, Toast, EmptyState,
ConfirmDialog (only for irreversible steps).

## Writing

Short, verb-first, never alarmist: "Reclaimable" not "Problems found".

## Icon

A kestrel seen from below, wings spread, hovering — the bird that watches everything from above.
Amber wings on a deep slate squircle; a single bright eye-dot at the centre. At 16 px it reduces to
the wing silhouette.
