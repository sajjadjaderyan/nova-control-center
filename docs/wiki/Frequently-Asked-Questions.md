# Frequently Asked Questions

## Does Nova require Administrator mode?

No. UAC is required only for service registration/repair.

## Why does the service continue after Nova closes?

It is an independent Windows Service and is designed to keep polling.

## Why are fan sensors missing on my laptop?

Some laptop fans are controlled through an embedded controller and are not exposed to public Windows sensor APIs. Nova does not fabricate readings.

## Can the app be moved?

Yes. Run the repair command after moving it.

## Where are binaries?

Use GitHub Releases. The repository contains source and build instructions.
