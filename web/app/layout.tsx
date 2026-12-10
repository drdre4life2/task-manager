import type { Metadata } from "next";
import { SessionBootstrap } from "./_components/session";
import "./globals.css";

export const metadata: Metadata = {
  title: { default: "Task Management", template: "%s | Task Management" },
  description: "Manage your tasks and track their status.",
};

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html lang="en">
      <body>
        <SessionBootstrap />
        {children}
      </body>
    </html>
  );
}
