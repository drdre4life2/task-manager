import { Suspense } from "react";
import { TaskDetailScreen, TaskLoading } from "@/components/tasks/task-screens";

export default function Page() {
  return <Suspense fallback={<TaskLoading />}><TaskDetailScreen /></Suspense>;
}
