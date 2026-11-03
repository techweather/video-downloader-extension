import SwiftUI

/// SF Symbol for projects, everywhere they appear.
let projectSymbol = "briefcase"

/// The project picker at the top of the sidebar: "No Project" or the current one's name.
struct ProjectSwitcher: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        let project = model.currentProject
        Menu {
            ProjectMenuItems(model: model)
        } label: {
            HStack(spacing: 7) {
                Image(systemName: project == nil ? "tray" : "\(projectSymbol).fill")
                    .foregroundStyle(project == nil ? Color.secondary : Color.accentColor)
                    .frame(width: 16)
                Text(project?.name ?? "No Project")
                    .foregroundStyle(project == nil ? .secondary : .primary)
                    .lineLimit(1)
                    .truncationMode(.tail)
                Spacer(minLength: 4)
                Image(systemName: "chevron.up.chevron.down")
                    .font(.caption2.weight(.semibold))
                    .foregroundStyle(.secondary)
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 6)
            .background(.quaternary.opacity(0.7), in: RoundedRectangle(cornerRadius: 7))
            .contentShape(RoundedRectangle(cornerRadius: 7))
            // One control for VoiceOver, not an icon, a name and a chevron.
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(project.map { "Project: \($0.name)" } ?? "No Project")
        }
        .menuStyle(.button)
        .buttonStyle(.plain)
        .menuIndicator(.hidden)
        .help(project.map { "Saving to the “\($0.name)” project. Click to switch or close it." }
              ?? "Start a project to keep one job's downloads in their own folder")
        .disabled(model.connection != .connected)
    }
}

/// What the project menu offers. Shared by the sidebar switcher and the File menu.
struct ProjectMenuItems: View {
    let model: AppModel

    var body: some View {
        let current = model.currentProject
        Button("New Project…") { model.requestNewProject() }
        if !model.recentProjects.isEmpty {
            Divider()
            Section("Recent Projects") {
                ForEach(model.recentProjects) { project in
                    Toggle(project.name, isOn: Binding(
                        get: { current?.id == project.id },
                        set: { on in on ? model.switchProject(to: project) : model.closeProject() }))
                }
            }
        }
        Divider()
        Button("Close Project") { model.closeProject() }
            .disabled(current == nil)
        Button("Show in Finder") { if let current { model.showInFinder(current) } }
            .disabled(current == nil)
        Button("Rename…") { model.renamingProject = current }
            .disabled(current == nil)
        Button("Delete…") { model.deletingProject = current }
            .disabled(current == nil)
    }
}

/// Asks for a project's name: to start a new one, or to rename the current one.
struct ProjectNameSheet: View {
    enum Purpose { case create, rename(Project) }

    let purpose: Purpose
    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @State private var name = ""
    @State private var error: String?
    @State private var working = false
    @FocusState private var fieldFocused: Bool

    private var trimmed: String { name.trimmingCharacters(in: .whitespacesAndNewlines) }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(isCreate ? "New Project" : "Rename Project")
                .font(.headline)
            Text(explanation)
                .font(.callout)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            TextField("Project name", text: $name, prompt: Text("Project name"))
                .textFieldStyle(.roundedBorder)
                .labelsHidden()
                .focused($fieldFocused)
                .onSubmit(submit)
                .onChange(of: name) { error = nil }
            if let error {
                Text(error)
                    .font(.callout)
                    .foregroundStyle(.red)
                    .fixedSize(horizontal: false, vertical: true)
            }
            HStack {
                Spacer()
                Button("Cancel", role: .cancel) { dismiss() }
                    .keyboardShortcut(.cancelAction)
                Button(isCreate ? "Create" : "Rename", action: submit)
                    .keyboardShortcut(.defaultAction)
                    .disabled(trimmed.isEmpty || working)
            }
            .padding(.top, 4)
        }
        .padding(20)
        .frame(width: 380)
        .onAppear {
            if case .rename(let project) = purpose { name = project.name }
            fieldFocused = true
        }
    }

    private var isCreate: Bool {
        if case .create = purpose { return true }
        return false
    }

    private var explanation: String {
        switch purpose {
        case .create:
            "Everything you download saves to a folder with this name inside \(model.baseSaveFolderName), until you close the project."
        case .rename:
            "The project's folder is renamed too. Downloads already in it stay with it."
        }
    }

    private func submit() {
        guard !trimmed.isEmpty, !working else { return }
        working = true
        Task {
            defer { working = false }
            do {
                switch purpose {
                case .create: try await model.createProject(named: trimmed)
                case .rename(let project): try await model.renameProject(project, to: trimmed)
                }
                dismiss()
            } catch {
                self.error = error.localizedDescription
            }
        }
    }
}

extension View {
    /// The New Project and Rename sheets, and the Delete confirmation, for one window.
    func projectSheets(_ model: AppModel) -> some View {
        @Bindable var model = model
        return self
            .sheet(isPresented: $model.showNewProject) {
                ProjectNameSheet(purpose: .create)
            }
            .sheet(item: $model.renamingProject) { project in
                ProjectNameSheet(purpose: .rename(project))
            }
            .confirmationDialog(
                "Delete the project “\(model.deletingProject?.name ?? "")”?",
                isPresented: Binding(get: { model.deletingProject != nil },
                                     set: { if !$0 { model.deletingProject = nil } }),
                presenting: model.deletingProject
            ) { project in
                Button("Delete Project", role: .destructive) { model.deleteProject(project) }
                Button("Cancel", role: .cancel) {}
            } message: { _ in
                Text("dlwithit forgets the project. Its folder and files stay where they are on disk, and its downloads stay in Library.")
            }
    }
}
