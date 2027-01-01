# Contributing to the Serilog project

When contributing please keep in mind our [Code of Conduct](CODE_OF_CONDUCT.md).

Serilog has long been a community-driven project, and your contributions are welcome and appreciated. Historically, contributions have been made primarily by pull request. Changes in how software is built, and in the asymmetry between authoring time and reviewing time, mean that this is not longer the optimal way to make a contribution.

Here's what you can do, and where to start.

## Report a bug

The most important thing  you can do when reporting a bug in the Serilog project is to explain its impact on your actual, real-world usage.

We're not interested in reports of hypothetical bugs, or bugs in esoteric situations and edge cases that no one is likely to ever encounter. We want to put effort into fixes that actually matter, and work hard to integrate fixes elegantly into the codebase. This also stands for performance improvements: code intending to improve performance often degrades quality in other ways, so unless it's on your radar in real-world profiles, please don't report it here.

When using AI to assemble a bug report, please do background work offline, and provide only a short summary, ideally in your own words, in the issue you raise on GitHub. No bug report should ever require more than a screen of prose and examples in its initial description. Optimize for the time it takes a human maintainer to triage the report; if more details are required, someone will request them.

## Request a feature

Before requesting a feature, consider whether you can implement it in your own codebase using one of the extension points Serilog already supports. If you're unsure, please feel free to open an issue describing your requirement and asking for pointers.

Serilog is geared strongly towards providing a minimal, extensible core, so that many diverse scenarios can be served without accumulating an unwieldy, incoherent codebase. In its sinks and integrations, minimalism also serves to make extensions readily "forkable", so that tweaked versions of Serilog libraries need only build on a small initial codebase.

Very few features now require actual core Serilog changes, but, if you've discovered one and it's valuable in your real-world usage, that's a great thing for us to know. Carefully-considered, human-authored feature requests are greatly appreciated.

## Contribute an extension

Historically, we maintained centralized lists of community sinks and extensions in this project. This is no longer a goal; the existing lists of sinks and extensions are unmaintained. If you create and publish a new sink or extension for Serilog, please feel free to drop a note on the issue tracker announcing it here.
