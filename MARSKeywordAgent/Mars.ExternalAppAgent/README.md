# Mars.ExternalAppAgent

Windows-only DLL for the independent MARS Engine. It does not parse TestCase Editor payloads or call WebCore.

## Engine integration

1. Keep one `ExternalAppExecutionSession` per Engine test execution; it must never be shared between runs.
2. In the `ActiveProcess` keyword handler, map `para` to `ActiveProcessRequest.WindowTitlePrefix` and `TcJson.data` to `ActiveProcessRequest.ProcessName`, then call `session.Active(...)`. For example, `ActiveProcess(null, "Document", null, "Word")` activates the visible `WINWORD` window whose title starts with `Document`. Other process names are matched by executable name, with or without `.exe`.
3. Serialize `ExternalAppResult.ToKeywordResponse()` to return `{ "status": "Ok" | "Failed", "message": "Success" | <error message>, "ExternalData": <process ID> | <error detail> }` through the existing Engine report pipeline.
4. In `Snapshot` when the parameter is `ExternalKeywords`, call `session.Snapshot(screenshotDirectory)`, then report its result. The screenshot is one image of the maximized window's complete visible area; it does not scroll or stitch document content. Snapshot does not close the process.
5. In the `CloseProcess` keyword handler, parse a runtime PID from `TcJson.data` and call `session.Close(pid)`. For an empty or `DEFAULT` design-time data value, call `session.Close()` to close the PID saved by the latest successful `ActiveProcess`.

`CloseProcess` clears the saved PID only after that PID closes successfully. The Agent first requests a graceful main-window close, then force-kills only if the configured timeout expires.

## Screenshot location

Pass the Engine's execution artifact directory as `ScreenshotDirectory`. If omitted, images are saved under `%TEMP%\MARS\ExternalScreenshots`.
