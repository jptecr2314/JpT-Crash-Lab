# Jp.T Crash Lab local adapter

Use SKILL.md for the workflow. Run `python -B crashlab.py tools` for the tool schemas and README.md for the host configuration and examples.

- Use the player's offline lab only while authorized. Check get_status before submitting work.
- Never read old QA queues to control the game. Use the supported tools. Do not resubmit a timed-out request.
- Use returned case-sensitive catalog keys. Sandbox coordinates and velocities are metres and m/s. Standard settings use SpeedKmh.
- Report final take IDs and paths. A camera image or a joint notification alone does not establish failure.
- Keep mod edits, code execution, installation and publication outside the adapter. This package needs no admin privileges or network access.
