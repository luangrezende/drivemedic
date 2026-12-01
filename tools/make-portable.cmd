@echo off
rem Builds the portable (USB) folder in artifacts\portable\Overtune. Pass the script options through:
rem   tools\make-portable.cmd -OllamaVersion v0.13.0 [-Model qwen2.5:3b]
rem   tools\make-portable.cmd -OllamaFrom "%LOCALAPPDATA%\Programs\Ollama"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0make-portable.ps1" %*
