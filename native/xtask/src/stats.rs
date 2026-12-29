//! The arithmetic of the enablement gate (spec 26 section 6.4): medians, the speedup and the decision.

/// The speedup from which the core is on by default (FR-NAT-191).
pub const ENABLE_AT: f64 = 1.5;

/// The median of `values`: the one in the middle, or the mean of the two in the middle. `None` without values and for a
/// value that is no finite number.
#[must_use]
pub fn median(values: &[f64]) -> Option<f64> {
    if values.iter().any(|value| !value.is_finite()) {
        return None;
    }
    let mut sorted = values.to_vec();
    sorted.sort_by(f64::total_cmp);
    let upper = *sorted.get(sorted.len() / 2)?;
    if sorted.len() % 2 == 1 {
        return Some(upper);
    }
    let lower = *sorted.get(sorted.len() / 2 - 1)?;
    Some(f64::midpoint(lower, upper))
}

/// The speedup over all pages: exp(mean over p of ln(managed(p) / native(p))). Each pair is the time of the managed and of
/// the native backend for one page. `None` without pages and for a time that is not above zero.
#[must_use]
pub fn speedup(pages: &[(f64, f64)]) -> Option<f64> {
    let above_zero = |time: f64| time.is_finite() && time > 0.0;
    if pages.is_empty()
        || pages
            .iter()
            .any(|&(managed, native)| !above_zero(managed) || !above_zero(native))
    {
        return None;
    }
    let sum: f64 = pages
        .iter()
        .map(|&(managed, native)| (managed / native).ln())
        .sum();
    let count = u32::try_from(pages.len()).ok()?;
    Some((sum / f64::from(count)).exp())
}

/// Whether the core is on by default: the speedup is at least [`ENABLE_AT`] and the parity job passed.
#[must_use]
pub fn enabled(speedup: f64, parity_passed: bool) -> bool {
    parity_passed && speedup >= ENABLE_AT
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_median_of_an_odd_count_is_the_middle_value() {
        assert_eq!(median(&[3.0]), Some(3.0));
        assert_eq!(median(&[9.0, 1.0, 4.0]), Some(4.0));
        let fifteen: Vec<f64> = (1..=15).rev().map(f64::from).collect();
        assert_eq!(median(&fifteen), Some(8.0));
    }

    #[test]
    fn the_median_of_an_even_count_is_the_mean_of_the_two_in_the_middle() {
        assert_eq!(median(&[2.0, 1.0]), Some(1.5));
        assert_eq!(median(&[10.0, 1.0, 3.0, 4.0]), Some(3.5));
    }

    #[test]
    fn a_median_needs_finite_values() {
        assert_eq!(median(&[]), None);
        assert_eq!(median(&[1.0, f64::NAN]), None);
        assert_eq!(median(&[1.0, f64::INFINITY]), None);
    }

    // By hand: factors 2 and 8 have the geometric mean 4; 2, 1 and 1/2 have 1; 3, 3 and 24 have the cube root of 216, 6.
    #[test]
    fn the_speedup_is_the_geometric_mean_of_the_factors() {
        for (pages, expected) in [
            (vec![(10.0, 5.0), (8.0, 1.0)], 4.0),
            (vec![(10.0, 5.0), (3.0, 3.0), (1.0, 2.0)], 1.0),
            (vec![(3.0, 1.0), (6.0, 2.0), (12.0, 0.5)], 6.0),
            (vec![(24.0, 16.0)], 1.5),
        ] {
            let found = speedup(&pages).unwrap();
            assert!((found - expected).abs() < 1e-12, "{found} {expected}");
        }
    }

    // The arithmetic mean of the factors 1/4 and 4 is above 2; the speedup must not be.
    #[test]
    fn a_page_that_is_slower_counts_as_much_as_one_that_is_faster() {
        let found = speedup(&[(1.0, 4.0), (4.0, 1.0)]).unwrap();
        assert!((found - 1.0).abs() < 1e-12);
    }

    #[test]
    fn a_speedup_needs_times_above_zero() {
        assert_eq!(speedup(&[]), None);
        assert_eq!(speedup(&[(1.0, 0.0)]), None);
        assert_eq!(speedup(&[(-1.0, 1.0)]), None);
        assert_eq!(speedup(&[(f64::NAN, 1.0)]), None);
    }

    #[test]
    fn the_core_is_on_from_a_speedup_of_one_and_a_half_with_parity() {
        assert!(!enabled(1.49, true));
        assert!(enabled(1.50, true));
        assert!(enabled(1.51, true));
        for factor in [1.49, 1.50, 1.51, 10.0] {
            assert!(!enabled(factor, false));
        }
        assert!(!enabled(f64::NAN, true));
    }
}
