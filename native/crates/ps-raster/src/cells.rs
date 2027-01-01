//! The cells of a path: per pixel, the signed height of the edge pieces in it and their area (spec 25 section 6.3 step 3,
//! FR-RAS-041).
//!
//! An edge is split at every row and column boundary. A piece of the signed height dy that enters its cell at `entry` and
//! leaves it at `exit`, both measured from the left side of the cell, adds dy to the cover and dy * (entry + exit) to the
//! area. A piece belongs to the column of its smaller x; one that runs along a boundary belongs to the column on its right.
//!
//! The x at a row boundary and the y at a column boundary are rounded to the nearest unit, halves up, and shared by the
//! pieces on both sides, so the pieces of an edge add up to its height exactly. Positions are `i64`. An edge that is longer
//! than 2^31 units needs `i128` products. The sums of a cell wrap around in `i32`: they do not depend on the order of the
//! edges and are exact for every winding number up to 16,383.

use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::cancel::Cancel;
use crate::edges::{FixedEdge, PixelBox, rows};
use crate::fixed::{FRACTION_BITS, ONE, cell_of};
use crate::sweep::RasterError;

/// The end of a list of nodes.
const NONE: u32 = u32::MAX;

/// The most pixels of a buffer that gets a table of its cells: 4 MB.
const MOST_TABLE_PIXELS: usize = 1 << 20;

/// The most pixels of a buffer that keeps the sums of every pixel from the start: 32 KB. A glyph or a small shape touches a good
/// part of its box, and there a sum has its place without a search.
const MOST_DENSE_PIXELS: usize = 1 << 12;

/// The sums of one pixel.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Cell {
    /// The column.
    pub column: i32,
    /// The signed height, positive downward, in 1/256 pixel.
    pub cover: i32,
    /// The sum of dy * (entry + exit).
    pub area: i32,
}

#[derive(Debug, Clone, Copy)]
struct Node {
    cell: Cell,
    next: u32,
}

/// The cells of one path. A small box has the sums of all of its pixels. A larger one has a linked list per row in the order of the
/// columns, all in one array. The arrays are kept from path to path.
#[derive(Debug)]
pub struct CellBuffer {
    bounds: PixelBox,
    /// Cover and area of each pixel, row by row; empty when the lists have them.
    dense: Buffer<[i32; 2]>,
    heads: Buffer<u32>,
    nodes: Buffer<Node>,
    /// The node that was used last and its row: an edge walks its cells in order.
    last: Option<(u32, i32)>,
    /// The nodes that were passed in the lists since the last reset.
    passed: usize,
    /// The node of each pixel, once the lists cost more than this table: an outline with a million edges on a few rows passed a hundred
    /// nodes for each cell. Empty before that.
    table: Buffer<u32>,
}

impl Default for CellBuffer {
    fn default() -> Self {
        Self::new()
    }
}

fn index(value: u32) -> usize {
    usize::try_from(value).unwrap_or(usize::MAX)
}

/// How far a column or a row is after the first one; `None` before it.
fn offset(value: i32, first: i32) -> Option<usize> {
    usize::try_from(i64::from(value) - i64::from(first)).ok()
}

impl CellBuffer {
    /// An empty buffer.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            bounds: PixelBox {
                left: 0,
                top: 0,
                right: 0,
                bottom: 0,
            },
            dense: Buffer::new(),
            heads: Buffer::new(),
            nodes: Buffer::new(),
            last: None,
            passed: 0,
            table: Buffer::new(),
        }
    }

    /// The pixels that the buffer covers.
    #[must_use]
    pub const fn bounds(&self) -> PixelBox {
        self.bounds
    }

    /// The number of cells.
    #[must_use]
    pub fn len(&self) -> usize {
        let touched = self.dense.iter().filter(|sums| **sums != [0; 2]);
        self.nodes.len().saturating_add(touched.count())
    }

    /// Whether there is no cell.
    #[must_use]
    pub fn is_empty(&self) -> bool {
        self.len() == 0
    }

    /// The most runs of a row that a sweep gives, which are no more than its pixels: each cell ends a run and makes one.
    #[must_use]
    pub fn most_runs(&self) -> usize {
        let width = self.bounds.width();
        if self.dense.is_empty() {
            let most = self.nodes.len().saturating_mul(2).saturating_add(1);
            most.min(width)
        } else {
            width
        }
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.dense.release(budget);
        self.heads.release(budget);
        self.nodes.release(budget);
        self.table.release(budget);
        *self = Self::new();
    }

    /// Removes the cells and sets the pixels of the next ones; `None` leaves a buffer without rows.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn reset(&mut self, bounds: Option<PixelBox>, budget: &Budget) -> Result<(), BudgetError> {
        self.bounds = Self::new().bounds;
        self.nodes.clear();
        self.last = None;
        self.passed = 0;
        self.table.clear();
        self.dense.clear();
        self.heads.clear();
        let Some(bounds) = bounds else {
            return Ok(());
        };
        let rows = i64::from(bounds.bottom) - i64::from(bounds.top);
        let rows = usize::try_from(rows.max(0)).map_err(|_| BudgetError::Overflow)?;
        match rows.checked_mul(bounds.width()) {
            Some(pixels) if pixels <= MOST_DENSE_PIXELS => {
                self.dense.fill(budget, pixels, [0; 2])?;
            }
            _ => self.heads.fill(budget, rows, NONE)?,
        }
        self.bounds = bounds;
        Ok(())
    }

    fn head(&self, row: i32) -> Option<usize> {
        let row = i64::from(row) - i64::from(self.bounds.top);
        usize::try_from(row)
            .ok()
            .filter(|&row| row < self.heads.len())
    }

    /// The pixels of a row of the bounds.
    fn width(&self) -> usize {
        usize::try_from(i64::from(self.bounds.right) - i64::from(self.bounds.left)).unwrap_or(0)
    }

    /// The place of a pixel of the bounds in the table; `None` before there is one.
    fn place(&self, head: usize, column: i32) -> Option<usize> {
        if self.table.is_empty() {
            return None;
        }
        let column = usize::try_from(i64::from(column) - i64::from(self.bounds.left)).ok()?;
        head.checked_mul(self.width())?.checked_add(column)
    }

    /// Makes the table when the lists have cost more than it does. Without the memory for it the lists go on.
    fn make_table(&mut self, budget: &Budget) {
        let Some(pixels) = self.width().checked_mul(self.heads.len()) else {
            return;
        };
        if !self.table.is_empty()
            || pixels > MOST_TABLE_PIXELS
            || self.passed <= pixels.saturating_mul(4)
        {
            return;
        }
        if self.table.fill(budget, pixels, NONE).is_err() {
            // The next try is as far away as the first one was.
            self.table.clear();
            self.passed = 0;
            return;
        }
        for row in 0..self.heads.len() {
            let mut next = self.heads.get(row).copied().unwrap_or(NONE);
            while let Some(node) = self.nodes.get(index(next)).copied() {
                self.note(row, node.cell.column, next);
                next = node.next;
            }
        }
    }

    /// Enters a node into the table, if there is one.
    fn note(&mut self, head: usize, column: i32, node: u32) {
        if let Some(place) = self.place(head, column)
            && let Some(entry) = self.table.get_mut(place)
        {
            *entry = node;
        }
    }

    /// Adds to the cell of a pixel. A row outside the bounds and a column right of them are ignored; a column left of them
    /// adds its cover to the first column.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn add(
        &mut self,
        column: i32,
        row: i32,
        cover: i32,
        area: i32,
        budget: &Budget,
    ) -> Result<(), BudgetError> {
        if column >= self.bounds.right {
            return Ok(());
        }
        let (column, area) = if column < self.bounds.left {
            (self.bounds.left, 0)
        } else {
            (column, area)
        };
        if !self.dense.is_empty() {
            let place = self.dense_row(row).zip(offset(column, self.bounds.left));
            if let Some((row, column)) = place
                && let Some([covers, areas]) = self.dense.get_mut(row.saturating_add(column))
            {
                *covers = covers.wrapping_add(cover);
                *areas = areas.wrapping_add(area);
            }
            return Ok(());
        }
        let Some(head) = self.head(row) else {
            return Ok(());
        };

        self.make_table(budget);
        if let Some(place) = self.place(head, column)
            && let Some(&known) = self.table.get(place)
            && let Some(node) = self.nodes.get_mut(index(known))
        {
            node.cell.cover = node.cell.cover.wrapping_add(cover);
            node.cell.area = node.cell.area.wrapping_add(area);
            self.last = Some((known, row));
            return Ok(());
        }

        let mut previous = NONE;
        let mut current = self.heads.get(head).copied().unwrap_or(NONE);
        if let Some((last, last_row)) = self.last
            && last_row == row
            && let Some(node) = self.nodes.get(index(last))
            && node.cell.column <= column
        {
            current = last;
        }
        while let Some(node) = self.nodes.get_mut(index(current)) {
            if node.cell.column == column {
                node.cell.cover = node.cell.cover.wrapping_add(cover);
                node.cell.area = node.cell.area.wrapping_add(area);
                self.last = Some((current, row));
                return Ok(());
            }
            if node.cell.column > column {
                break;
            }
            previous = current;
            current = node.next;
            self.passed = self.passed.saturating_add(1);
        }

        let added = u32::try_from(self.nodes.len())
            .ok()
            .filter(|&index| index != NONE)
            .ok_or(BudgetError::Overflow)?;
        let node = Node {
            cell: Cell {
                column,
                cover,
                area,
            },
            next: current,
        };
        self.nodes.push(budget, node)?;
        if let Some(previous) = self.nodes.get_mut(index(previous)) {
            previous.next = added;
        } else if let Some(head) = self.heads.get_mut(head) {
            *head = added;
        }
        self.note(head, column, added);
        self.last = Some((added, row));
        Ok(())
    }

    /// Where the sums of a row begin; `None` for a row above the bounds.
    fn dense_row(&self, row: i32) -> Option<usize> {
        offset(row, self.bounds.top)?.checked_mul(self.bounds.width())
    }

    /// The cells of a row from left to right; none for a row outside the bounds. A pixel whose sums are 0 may be left out.
    pub fn row(&self, row: i32) -> impl Iterator<Item = Cell> + '_ {
        let sums = self.dense_row(row).and_then(|start| {
            let end = start.checked_add(self.bounds.width())?;
            self.dense.get(start..end)
        });
        let sums = (self.bounds.left..).zip(sums.unwrap_or_default());
        let dense = sums.filter_map(|(column, &[cover, area])| {
            ((cover, area) != (0, 0)).then_some(Cell {
                column,
                cover,
                area,
            })
        });
        let mut next = self
            .head(row)
            .and_then(|head| self.heads.get(head))
            .copied()
            .unwrap_or(NONE);
        let listed = core::iter::from_fn(move || {
            let node = self.nodes.get(index(next))?;
            next = node.next;
            Some(node.cell)
        });
        listed.chain(dense)
    }
}

/// Replaces the cells by those of a path within `clip`. The flag is polled for each edge.
///
/// # Errors
///
/// [`RasterError::Budget`] and [`RasterError::Cancelled`].
pub fn accumulate(
    edges: &[FixedEdge],
    clip: &PixelBox,
    cells: &mut CellBuffer,
    budget: &Budget,
    cancel: Cancel<'_>,
) -> Result<(), RasterError> {
    // A row is not touched by an edge that ends on its upper side.
    let touched = rows(edges, clip, cell_of, |y| cell_of(y - 1) + 1, cancel)?;
    cells.reset(touched, budget)?;
    if touched.is_some() {
        for edge in edges {
            cancel.check()?;
            add_edge(*edge, cells, budget)?;
        }
    }
    Ok(())
}

/// Adds the pieces of one edge.
///
/// # Errors
///
/// The refusal of the budget or the allocator.
pub fn add_edge(
    edge: FixedEdge,
    cells: &mut CellBuffer,
    budget: &Budget,
) -> Result<(), BudgetError> {
    let FixedEdge { x0, y0, x1, y1 } = edge;
    if y0 == y1 || cells.bounds.left >= cells.bounds.right {
        return Ok(());
    }
    // The walk goes down; an edge that goes up has the same pieces with the opposite sign.
    let (from, to, sign) = if y0 < y1 {
        ([x0, y0], [x1, y1], 1)
    } else {
        ([x1, y1], [x0, y0], -1)
    };
    let ([x0, y0], [x1, y1]) = (from.map(i64::from), to.map(i64::from));
    let (dx, dy) = (x1 - x0, y1 - y0);
    let limit = i64::from(i32::MAX);
    let first = cell_of(y0).max(i64::from(cells.bounds.top));
    let last = cell_of(y1 - 1).min(i64::from(cells.bounds.bottom) - 1);
    let mut walk = Walk {
        x0,
        y0,
        x1,
        y1,
        dx,
        dy,
        sign,
        is_long: dx.abs() > limit || dy > limit,
        left: i64::from(cells.bounds.left),
        right: i64::from(cells.bounds.right),
        cells,
        budget,
    };
    let mut y = y0.max(first << FRACTION_BITS);
    let mut x = walk.x_at(y);
    for row in first..=last {
        let next_y = y1.min((row + 1) << FRACTION_BITS);
        let next_x = walk.x_at(next_y);
        // The rows are those of the bounds.
        let row = i32::try_from(row).map_err(|_| BudgetError::Overflow)?;
        walk.row(row, [x, y], [next_x, next_y])?;
        (x, y) = (next_x, next_y);
    }
    Ok(())
}

/// n / d for d > 0, rounded to the nearest integer, halves up.
fn round_div(n: i64, d: i64) -> i64 {
    let floor = n.div_euclid(d);
    let rest = n - (floor * d);
    if 2 * rest >= d { floor + 1 } else { floor }
}

/// a * b / d like [`round_div`], for products beyond `i64`. The quotient lies within the extent of an edge.
fn round_div_long(a: i64, b: i64, d: i64) -> i64 {
    let (n, d) = (i128::from(a) * i128::from(b), i128::from(d));
    let floor = n.div_euclid(d);
    let rest = n - (floor * d);
    let nearest = if 2 * rest >= d { floor + 1 } else { floor };
    i64::try_from(nearest).unwrap_or(0)
}

/// One edge that goes down, and the columns [left, right) that it is walked through.
struct Walk<'a> {
    x0: i64,
    y0: i64,
    x1: i64,
    y1: i64,
    dx: i64,
    dy: i64,
    sign: i32,
    is_long: bool,
    left: i64,
    right: i64,
    cells: &'a mut CellBuffer,
    budget: &'a Budget,
}

impl Walk<'_> {
    fn divide(&self, a: i64, b: i64, d: i64) -> i64 {
        if self.is_long {
            round_div_long(a, b, d)
        } else {
            round_div(a * b, d)
        }
    }

    /// The x of the edge at a height; the ends are exact.
    fn x_at(&self, y: i64) -> i64 {
        if y == self.y0 || self.dx == 0 {
            self.x0
        } else if y == self.y1 {
            self.x1
        } else {
            self.x0 + self.divide(self.dx, y - self.y0, self.dy)
        }
    }

    /// The height of the edge at an x, kept in [low, high]. The edge is not vertical.
    fn y_at(&self, x: i64, low: i64, high: i64) -> i64 {
        let offset = (x - self.x0) * self.dx.signum();
        let y = self.y0 + self.divide(self.dy, offset, self.dx.abs());
        y.max(low).min(high)
    }

    /// The part of the edge in one row.
    fn row(&mut self, row: i32, from: [i64; 2], to: [i64; 2]) -> Result<(), BudgetError> {
        let ([xa, ya], [xb, yb]) = (from, to);
        if xa > xb {
            return self.leftward(row, from, to);
        }
        let mut column = cell_of(xa);
        let (mut x, mut y) = (xa, ya);
        if column < self.left {
            // The height left of the box is summed in one step.
            let side = self.left << FRACTION_BITS;
            if xb <= side {
                return self.left_of_box(row, yb - ya);
            }
            y = self.y_at(side, ya, yb);
            self.left_of_box(row, y - ya)?;
            (column, x) = (self.left, side);
        }
        while column < self.right {
            let start = column << FRACTION_BITS;
            let end = start + ONE;
            if xb <= end {
                return self.piece(row, column, [x - start, xb - start], yb - y);
            }
            let next = self.y_at(end, y, yb);
            self.piece(row, column, [x - start, ONE], next - y)?;
            (column, x, y) = (column + 1, end, next);
        }
        Ok(())
    }

    /// The part of the edge in one row when it runs to the left. A start on a boundary is the right side of a cell.
    fn leftward(&mut self, row: i32, from: [i64; 2], to: [i64; 2]) -> Result<(), BudgetError> {
        let ([xa, ya], [xb, yb]) = (from, to);
        let mut column = cell_of(xa - 1);
        let (mut x, mut y) = (xa, ya);
        if column >= self.right {
            let side = self.right << FRACTION_BITS;
            if xb >= side {
                return Ok(());
            }
            y = self.y_at(side, ya, yb);
            (column, x) = (self.right - 1, side);
        }
        while column >= self.left {
            let start = column << FRACTION_BITS;
            if xb >= start {
                return self.piece(row, column, [x - start, xb - start], yb - y);
            }
            let next = self.y_at(start, y, yb);
            self.piece(row, column, [x - start, 0], next - y)?;
            (column, x, y) = (column - 1, start, next);
        }
        self.left_of_box(row, yb - y)
    }

    /// A piece in a cell of the box: `ends` are within [0, 256] and `height` as well.
    fn piece(
        &mut self,
        row: i32,
        column: i64,
        ends: [i64; 2],
        height: i64,
    ) -> Result<(), BudgetError> {
        if height == 0 {
            return Ok(());
        }
        let [entry, exit] = ends;
        let cover = self.sign * height as i32;
        let area = cover * (entry + exit) as i32;
        self.cells.add(column as i32, row, cover, area, self.budget)
    }

    /// Edges left of the box cover every pixel of the row.
    fn left_of_box(&mut self, row: i32, height: i64) -> Result<(), BudgetError> {
        self.piece(row, self.left, [0, 0], height)
    }
}
