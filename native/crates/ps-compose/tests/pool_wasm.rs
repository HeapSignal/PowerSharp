//! A build for WebAssembly without the feature `atomics` never starts a thread (T26.12.05, FR-NAT-124).
#![cfg(all(target_family = "wasm", not(target_feature = "atomics")))]
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::unreachable)]

use std::sync::Mutex;

use ps_compose::Pool;

#[test]
fn no_worker_starts_whatever_the_most_is() {
    for max_threads in [0, 1, 2, 8, u32::MAX] {
        let mut pool = Pool::with_spawn(max_threads, Box::new(|_| unreachable!("no thread")));
        let done = Mutex::new(Vec::new());
        pool.run(5, &|row| done.lock().unwrap().push(row));

        assert_eq!(*done.lock().unwrap(), [0, 1, 2, 3, 4]);
        assert_eq!(pool.worker_count(), 0);
    }
}
