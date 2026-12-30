# Accessibility audits of the documentation site

The goal is WCAG 2.2, level AA, for every page that `tools/DocsSite` writes (NFR-NFR-216). An audit is made before each release and added to the table. The files of the site are checked, not the published address.

| Date | Site | Pages | Result | Not checked |
|---|---|---|---|---|
| 2026-12-29 | 0.1, built from commit 1bba482e6 with the repairs below | 3,863 | 14 defects found and repaired. No open defect in what was checked | Screen readers; Safari and Firefox; touch; the zoom of the browser (narrow windows were used instead); high contrast modes; the spoken message after "Copy"; the pictures and files that can be downloaded |

So far no person has used the site with a screen reader. Until that is done, the site must not be called conforming to WCAG 2.2 AA.

## How an audit is made

1. Build the site. The build itself reads every page and ends with exit code 1 when a page breaks a rule of the first list below.

   ```bash
   dotnet run --project tools/DocsSite -c Release -- . artifacts/docs-site 0.1
   ```

2. Run the tests, which measure the contrast of the palette in the light and the dark theme:

   ```bash
   dotnet test --project tools/DocsSite.Tests -c Release
   ```

3. Open the first page, a guide, a page of the API reference, a diagnostic code, the schemas and the page for a missing address in a browser. Do the second list on each, in both themes.
4. Add a row to the table, with the defects and with everything that was not checked.

**Checked at every build** (`AccessibilityChecker`): the language, title and main region of a page; titles that no other page has; the order of headings; names of links, buttons, fields and navigation regions; alternative texts; names of table columns; tables that scroll can be reached with the keyboard; no positive `tabindex`; unique ids.

**Checked by hand:**

- Go through the page with the Tab key only. Each stop shows where the focus is, the order follows the page, and nothing holds the focus.
- Open the search with Ctrl+K, search, go down the results, close it with Escape. The focus is back where it was.
- Make the window 320 px wide. Nothing needs scrolling to the side, except tables and code.
- Zoom to 200 percent, and set the text spacing of criterion 1.4.12. No text is cut off.
- Read a guide with a screen reader: the headings, a table, a code block and the results of the search.

## Audit of 29 December 2026

The six kinds of pages were opened in Chrome without a window, at 1400, 800 and 320 px, light and dark, with and without the text spacing of 1.4.12. A script measured the contrast of all visible text, sizes of targets, names of controls and what is wider than the window. A second one pressed the keys. A third one read all pages as files.

| Criterion | What was wrong | Repair |
|---|---|---|
| 1.1.1 Non-text content | The slides of the first page had alternative texts that did not say what is on them | Each slide has its own text |
| 1.3.1 Info and relationships | The heading of one table column was empty | The column has a name |
| 1.3.1 Info and relationships | "On this page" showed the current section by its look only | `aria-current` says it too |
| 1.4.3 Contrast | The hint inside the search field was too pale | Darker text |
| 1.4.10 Reflow | The first page was wider than a window of 320 px | The columns can shrink, and long words break |
| 1.4.12 Text spacing | The header cut off its own text on narrow windows | The header wraps |
| 2.1.1 Keyboard | Wide tables of the API reference and the schemas could not be scrolled with the keyboard | Each is a named region that takes the focus |
| 2.1.4 Character key shortcuts | "/" opened the search, which gets in the way of speech input | Only Ctrl+K and Cmd+K |
| 2.4.2 Page titled | 36 pages had the title of another page | The section or namespace is added |
| 2.4.7 Focus visible | The focus was not visible on the shapes of the slide on the first page | A dark ring of 3 px |
| 2.5.8 Target size | Some links of the footer and the shapes were smaller than 24 px | At least 24 px |
| 3.2.2 On input | Choosing a version in the list changed the page at once, also with the arrow keys | A list of links |
| 4.1.2 Name, role, value | The search button had no name on narrow windows | A name that does not depend on the visible text |
| 4.1.3 Status messages | The number of results was not announced | A status region says it |

After the repairs the least contrast that was measured is 6.06 to 1 in the light and 6.65 to 1 in the dark theme (4.5 is needed). At 320 px no page is wider than the window. Only links inside sentences are smaller than 24 px, which 2.5.8 allows.

Criteria about sound, video, time limits, sign-in, dragging and input of personal data do not apply: the site has none of these.
