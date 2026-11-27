# PopMiMi 项目指引

本文件适用于整个仓库。每次完成功能开发、缺陷修复、文档维护或其他项目修改后，将相关提交推送到 `knsrz/PopMiMi`，并发布正式 GitHub Release。任务完成包括确认 Release 已公开且应用可以发现该版本。用户当次明确要求暂缓发布时，按当次要求执行。

## 提交与发布

1. 检查当前工作区和远端状态，保留用户已有修改，只提交本次任务相关文件。API 密钥、本地配置、测试数据和构建产物留在仓库之外。
2. 运行本次改动所需的检查和测试。检查远端已有标签与正式版本，递增 `PopMiMi.csproj` 中的 `Version`。常规修复和文档修改递增补丁版本，向后兼容的新功能递增次版本，破坏兼容性的改动递增主版本。
3. 提交并推送到远端默认分支。为实际发布的提交创建与项目版本相同的 `vX.Y.Z` 标签并推送。尊重仓库的分支保护规则，通过 PR 合并时为合并后的提交打标签。已经发布的版本使用新版本号修正。
4. 等待 `.github/workflows/release.yml` 完成两种架构的 Windows 构建和测试。确认 Release 草稿包含以下两份可执行安装包，且两份资产都已上传并有 SHA-256 摘要。
   - `PopMiMi-vX.Y.Z-win-arm64-Setup.exe`
   - `PopMiMi-vX.Y.Z-win-x64-Setup.exe`
5. 写明本版改动，将草稿发布为最新的正式 Release。例如，准备好发布说明后运行 `gh release edit vX.Y.Z -R knsrz/PopMiMi --verify-tag --draft=false --latest --notes-file <发布说明文件>`。应用内「检查更新」通过 GitHub 的 `releases/latest` 接口读取正式版本，安装包文件名应保持上面的格式。
6. 发布后检查 `releases/latest` 返回的新标签、两个下载链接和摘要，并在完成说明中给出版本号、Release 链接和验证结果。遇到构建、测试或上传失败时，修复并重新验证。确实无法继续时，说明卡在哪一步。
