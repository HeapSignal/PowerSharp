//! The index over a growing array.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

use ps_raster::Budget;
use ps_raster::hash_index::{HashIndex, mix};

#[test]
fn entries_are_found_also_when_their_hashes_are_equal() {
    let budget = Budget::new(1 << 20);
    let mut index = HashIndex::new();
    // Seven hashes for all entries, and a hash for each.
    for hashes in [7, 1000] {
        let hash = |entry: usize| mix(1, (entry % hashes) as u64);
        for entry in 0..1000 {
            assert_eq!(index.find(hash(entry), |found| found == entry), None);
            index.add(hash(entry), entry, &budget).unwrap();
        }
        for entry in 0..1000 {
            let found = index.find(hash(entry), |found| found == entry);
            assert_eq!(found, Some(entry));
        }
        assert_eq!(index.find(hash(1), |_| false), None);
        index.clear();
        assert_eq!(index.find(hash(1), |_| true), None);
    }
    index.release(&budget);
    assert_eq!(budget.used(), 0);
}

#[test]
fn a_refused_entry_leaves_the_others() {
    // A table of 128 places is refused.
    let budget = Budget::new(900);
    let mut index = HashIndex::new();
    let added =
        (0..100).take_while(|&entry| index.add(mix(0, entry), entry as usize, &budget).is_ok());
    let added = added.count();
    assert_eq!(added, 32);
    for entry in 0..added {
        assert!(
            index
                .find(mix(0, entry as u64), |found| found == entry)
                .is_some()
        );
    }
}
