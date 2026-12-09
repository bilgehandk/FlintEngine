---
status: proposed
---

# Five packages in one repository, released with one version

The five `com.bilgehandk.flint.*` packages share one Git tag and one version number, and OpenUPM builds all of them
from it. Per-package versions with prefixed tags were possible; we chose lockstep so that a user never has to work out
which versions fit together. The cost is that an unchanged package still gets a new release, and the published names
cannot be changed.
