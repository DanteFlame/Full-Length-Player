# Full-Length Player roadmap

## Automatic audio alignment after the consolidated Windows refresh

Gonzalo approved this follow-up for a later milestone. The current preview retains Manual Sync and its existing confirmation flow.

- Enable automatic analysis by default and offer an opt-out. Once both videos have loaded, run a fast background analysis with no modal dialog. Keep the interface responsive and playback paused. Never start playback automatically.
- Compare acoustic fingerprints across several separated spots or across the whole file. Refine the best offset on the existing 0.05-second grid using the convention `B = A + offset`. Test speech over the source, noise, silence, repeated intros and ambiguous matches.
- Apply the offset and lock only when confidence is high and independent samples agree. If evidence is weak, conflicting or unrelated, leave both playheads and the current alignment state untouched. Show only a brief, unobtrusive notice.
- Keep Manual Sync available. Preserve known offsets from restored sessions. Cancel pending analysis when either item is replaced, a seek or lock is requested, playback begins, solo mode is entered or the user opts out. Discard stale results after any such change. Check media identity and selected audio tracks before applying a result.
- Benchmark against the current manual analyzer before enabling automatic locking. Report false auto-locks on negative and ambiguous pairs, accepted positives within 0.05 seconds, abstentions, latency and CPU cost. Include local and authorized network fixtures. Validate on the user's Windows hardware before promotion.
