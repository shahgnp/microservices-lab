# COSTS.md — what this extraction cost

Read each line aloud right after the corresponding advantage demo. Keep it to
one minute total.

1. **Fault isolation cost:** a fallback path that is itself brand-new code —
   the last-known-price cache has never run in production, so it is another
   thing that can be wrong.

2. **Independent deployability cost:** a second process to start, stop, and
   keep in sync — `watch-health.sh` only exists because there are now two
   things to watch.

3. **Blast-radius cost:** a timeout value somebody had to pick and could pick
   wrong (`MarketDataFeed:RequestTimeoutMs`) — too low, and healthy calls
   fail; too high, and a stuck call slows the monolith anyway.

4. **Independent-scaling cost:** a round-robin instance list that is now a
   piece of configuration someone has to keep correct
   (`MarketDataFeed:InstanceUrls`) — adding or removing an instance is a
   deploy-time edit, not a code change.

5. **Independent-monitoring cost:** two `/health` endpoints to alert on
   instead of one — twice the surface to watch and two failure modes to
   reason about.
