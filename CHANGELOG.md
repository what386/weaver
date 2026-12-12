# Changelog

## [0.5.1] - 2026-12-12

- Fix multi-job exports from 3MFs sliced on a plate other than plate 1. OrcaSlicer now finds the combined G-code, including the plate-change routine, at the referenced plate's path.
- Write a checksum that matches the G-code stored in the exported 3MF.
- Add a solution, local development recipes, and GitHub workflows.
